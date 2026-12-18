using System.Text.Json.Serialization;

namespace FarClaim.Core;

public sealed class SupplyAgreement
{
    public int Id { get; set; }
    public SectorId Supplier { get; set; }
    public SectorId Destination { get; set; }
    public Material Material { get; set; }
    public int Units { get; set; }
    public int PricePerUnit { get; set; }
    public long PeriodTicks { get; set; }
    public int PeriodsTotal { get; set; }
    public int PeriodsBooked { get; set; }
    public long NextDueTick { get; set; }
    public bool Active { get; set; }
    public bool Breached { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Note { get; set; }
    public int LastOpportunityId { get; set; }
    public long CreatedTick { get; set; }
}

public sealed class TradeReport
{
    public int Id { get; set; }
    public string Author { get; set; } = "Freehold survey office";
    public string Method { get; set; } = "relay";
    public long Tick { get; set; }
    public SectorId Sector { get; set; }
    public Material Material { get; set; }
    public int Confidence { get; set; }
    public int Uncertainty { get; set; }
    public int Version { get; set; }
    public long FreshnessTicks { get; set; }
    public bool Exclusive { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Banner? ExclusiveBuyer { get; set; }
    public List<int> PermittedBuyers { get; set; } = [];
    public List<int> SoldBuyers { get; set; } = [];
    public string Subject { get; set; } = "";
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<int>? ActedBuyers { get; set; }
    public int BasePrice { get; set; }
}

public enum InsuranceCause { HullLoss, Piracy, LateDelivery }
public sealed class InsurancePolicy
{
    public int Id { get; set; }
    public ShipId Ship { get; set; }
    public FreightId Freight { get; set; }
    public Banner Beneficiary { get; set; }
    public int DeclaredValue { get; set; }
    public int Premium { get; set; }
    public int Deductible { get; set; }
    public InsuranceCause Cause { get; set; }
    public long BoundTick { get; set; }
    public bool Active { get; set; }
    public bool Claimed { get; set; }
    public int Paid { get; set; }
    public int Recovered { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Note { get; set; }
}

public sealed class RouteObservation
{
    public long Tick { get; set; }
    public SectorId Source { get; set; }
    public SectorId Destination { get; set; }
    public string Outcome { get; set; } = "safe";
    public int CargoValue { get; set; }
    public bool Escorted { get; set; }
}

public sealed class EscortRequest
{
    public int Id { get; set; }
    public SectorId Source { get; set; }
    public SectorId Destination { get; set; }
    public int Bounty { get; set; }
    public long CreatedTick { get; set; }
    public bool Fulfilled { get; set; }
}

public readonly record struct AgreementQuote(int PricePerPeriod, int TotalCommitment, int FutureExposure,
    long PeriodTicks, int Periods, string Payer, string? Blocker);
public readonly record struct RouteRiskReport(SectorId Source, SectorId Destination, int Samples, int Losses,
    int Delayed, int Blocked, int ObservedLossPercent, int UncertaintyPercent, bool EscortCoverage,
    string Guidance, bool EscortRequested);
public readonly record struct InsuranceQuote(int Premium, int Deductible, int MaximumCover, int RouteLossPercent,
    int SampleSize, int UncertaintyPercent, string? Blocker);
public readonly record struct ReportSaleQuote(int ReportId, int Price, int AgeSeconds, int Uncertainty,
    string? Blocker);

public sealed partial class CampaignState
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int NextAgreementId { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<SupplyAgreement>? Agreements { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int NextReportId { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<TradeReport>? TradeReports { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int NextPolicyId { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<InsurancePolicy>? InsurancePolicies { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int InsuranceReserve { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<RouteObservation>? RouteObservations { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<EscortRequest>? EscortRequests { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int NextEscortRequestId { get; set; }
}

public sealed partial class Campaign
{
    public const int AgreementCollateralDivisor = 4;
    public const int MaximumRouteObservations = 400;
    public const int ReportFreshnessSeconds = 120;
    public const int RouteRiskSampleFloor = 5;

    public IReadOnlyList<SupplyAgreement> Agreements => State.Agreements ?? [];

    public AgreementQuote QuoteSupplyAgreement(SectorId supplier, SectorId destination, Material material,
        int units, int pricePerUnit, int periods, int periodSeconds, int graceSeconds)
    {
        if (!Enum.IsDefined(material) || material is not (Material.Alloy or Material.Cells or Material.Ore or Material.Ice))
            return new(0, 0, 0, 0, 0, "Freehold treasury", "Choose a tradeable commodity.");
        if (!Valid(supplier) || !Valid(destination) || supplier == destination || At(supplier).Port is not { Owner: Banner.Freehold, Integrity: > 0 } ||
            At(destination).Port is not { Owner: Banner.Freehold, Integrity: > 0 })
            return new(0, 0, 0, 0, 0, "Freehold treasury", "Agreements require owned Freehold supplier and destination ports.");
        if (!FindLane(supplier, destination, Banner.Freehold, false, out _, out _))
            return new(0, 0, 0, 0, 0, "Freehold treasury", "No open route joins the agreement ports.");
        if (units is < 1 or > 24 || pricePerUnit is < 1 or > 250 || periods is < 1 or > 12 || periodSeconds is < 20 or > 300 || graceSeconds is < 0 or > 120)
            return new(0, 0, 0, 0, 0, "Freehold treasury", "Choose 1–24 t, 1–250 cr/t, 1–12 periods, 20–300s period and 0–120s grace.");
        var perPeriod = units * pricePerUnit;
        return new(perPeriod, perPeriod * periods, Math.Max(0, perPeriod * (periods - 1)),
            periodSeconds * (long)TicksPerSecond, periods, "Freehold treasury", null);
    }

    private ActionResult SignSupplyAgreement(SignAgreement cmd)
    {
        var quote = QuoteSupplyAgreement(cmd.Supplier, cmd.Destination, cmd.Material, cmd.Units, cmd.PricePerUnit,
            cmd.Periods, cmd.PeriodSeconds, cmd.GraceSeconds);
        if (quote.Blocker is { } blocker) return ActionResult.Reject(blocker);
        if (Credits < quote.PricePerPeriod)
            return ActionResult.Reject($"First agreement tranche needs {quote.PricePerPeriod:N0} cr.");
        if (State.Agreements is { Count: >= 16 }) return ActionResult.Reject("The agreement register is full.");
        if (!ReserveOpportunitySlot()) return ActionResult.Reject("No space for a new supply obligation.");
        var agreement = new SupplyAgreement
        {
            Id = ++State.NextAgreementId, Supplier = cmd.Supplier, Destination = cmd.Destination,
            Material = cmd.Material, Units = cmd.Units, PricePerUnit = cmd.PricePerUnit,
            PeriodTicks = cmd.PeriodSeconds * (long)TicksPerSecond, PeriodsTotal = cmd.Periods, Active = true,
            NextDueTick = State.Tick, CreatedTick = State.Tick,
            Note = $"grace={cmd.GraceSeconds}s"
        };
        (State.Agreements ??= []).Add(agreement);
        BookAgreementTranche(agreement, cmd.GraceSeconds);
        return ActionResult.Accept($"Supply agreement {agreement.Id}: {agreement.Units} t {agreement.Material} every " +
            $"{cmd.PeriodSeconds}s for {agreement.PeriodsTotal} periods at {agreement.PricePerUnit} cr/t; first tranche funded.");
    }

    private void BookAgreementTranche(SupplyAgreement agreement, int graceSeconds)
    {
        var cost = agreement.Units * agreement.PricePerUnit;
        Of(Banner.Freehold).Credits = checked(Of(Banner.Freehold).Credits - cost);
        var item = new SupplyOpportunity
        {
            Id = ++State.NextOpportunityId, CauseKey = $"agreement:{agreement.Id}:{agreement.PeriodsBooked + 1}",
            Episode = agreement.PeriodsBooked + 1, Sector = agreement.Destination, Material = agreement.Material,
            Units = agreement.Units, UnitsReserved = agreement.Units, RewardPerUnit = agreement.PricePerUnit,
            HeldCredits = cost, Revision = 1, CreatedTick = State.Tick,
            DeadlineTick = State.Tick + agreement.PeriodTicks + Math.Max(0, graceSeconds) * TicksPerSecond,
            Status = OpportunityStatus.Accepted, Evidence = $"agreement {agreement.Id} period {agreement.PeriodsBooked + 1}",
            Urgency = 00
        };
        (State.Opportunities ??= []).Add(item);
        agreement.PeriodsBooked++;
        agreement.LastOpportunityId = item.Id;
        agreement.NextDueTick += agreement.PeriodTicks;
        RecordEconomy(EconomyEntryKind.FreightReservation, agreement.Destination, Banner.Freehold,
            EconomyAccount.Faction, EconomyAccount.Escrow, cost);
    }

    private ActionResult CancelSupplyAgreement(CancelAgreement cmd)
    {
        if (State.Agreements?.Find(a => a.Id == cmd.Id) is not { } agreement)
            return ActionResult.Reject("Select an active supply agreement.");
        if (!agreement.Active) return ActionResult.Reject("That agreement is already closed.");
        agreement.Active = false;
        agreement.Note = "Cancelled; booked tranches retain their funded obligations.";
        return ActionResult.Accept($"Agreement {agreement.Id} cancelled for future periods; booked tranches remain funded.");
    }

    public IReadOnlyList<string> AgreementCalendar()
    {
        var rows = new List<string>();
        foreach (var agreement in State.Agreements ?? [])
        {
            if (!agreement.Active) continue;
            var remaining = Math.Max(0, agreement.PeriodsTotal - agreement.PeriodsBooked);
            rows.Add($"#{agreement.Id} {Catalog.Sector(agreement.Supplier).Name}->{Catalog.Sector(agreement.Destination).Name} " +
                $"{agreement.Units} t {agreement.Material} @ {agreement.PricePerUnit} cr/t · next {Math.Max(0, agreement.NextDueTick - State.Tick) / TicksPerSecond}s · " +
                $"{remaining} future tranches / {(long)remaining * agreement.Units * agreement.PricePerUnit:N0} cr exposure");
        }
        return rows;
    }

    internal void StepAgreements()
    {
        if (State.Agreements is not { Count: > 0 } list) return;
        foreach (var agreement in list)
        {
            if (!agreement.Active) continue;
            if (agreement.PeriodsBooked >= agreement.PeriodsTotal)
            {
                if (agreement.LastOpportunityId == 0 || FindOpportunity(agreement.LastOpportunityId) is not { } last ||
                    last.Status is OpportunityStatus.Filled or OpportunityStatus.Expired or OpportunityStatus.Cancelled or OpportunityStatus.Solved)
                {
                    agreement.Active = false;
                    agreement.Note = agreement.Note?.Contains("Breached", StringComparison.Ordinal) == true ? agreement.Note : "Completed";
                }
                continue;
            }
            if (State.Tick < agreement.NextDueTick) continue;
            var due = agreement.Units * agreement.PricePerUnit;
            if (Credits >= due)
            {
                if (!ReserveOpportunitySlot()) continue;
                BookAgreementTranche(agreement, 30);
                continue;
            }
            agreement.Active = false;
            agreement.Breached = true;
            var penalty = Math.Min(Math.Max(1, agreement.Units * agreement.PricePerUnit / AgreementCollateralDivisor),
                Math.Max(0, At(agreement.Supplier).Port?.Funds ?? 0));
            if (At(agreement.Supplier).Port is { } supplier && At(agreement.Destination).Port is { } destination)
            {
                supplier.Funds -= penalty;
                destination.Funds += penalty;
                RecordEconomy(EconomyEntryKind.FeederTransfer, agreement.Destination, Banner.Freehold,
                    EconomyAccount.Exchange, EconomyAccount.Exchange, penalty);
            }
            agreement.Note = $"Breached: unfunded tranche; penalty {penalty} cr settled to destination port.";
            EmitFact(SettlementFactKind.AgreementChanged, $"agreement:{agreement.Id}", $"agreement:{agreement.Id}:breach:{State.Tick}",
                actor: Banner.Freehold.ToString(), receiver: agreement.Destination.Value.ToString(), beneficiary: Banner.Freehold,
                quantity: agreement.Units, cost: penalty, detail: "agreement=breached");
        }
    }

    // ---------- 2E observations and reports ----------
    public ReportSaleQuote QuoteReportSale(int id, Banner buyer, out bool canSell)
    {
        canSell = false;
        if (State.TradeReports?.Find(r => r.Id == id) is not { } report)
            return new(id, 0, 0, 0, "Select a published observation report.");
        var age = (int)Math.Max(0, (State.Tick - report.Tick) / TicksPerSecond);
        var telemetry = new RelayTelemetry();
        telemetry.Refresh(this);
        var current = telemetry.Read(report.Sector);
        var price = Math.Max(0, report.BasePrice - report.Uncertainty / 2 - age);
        if (current.Source is RelayObservation.None or RelayObservation.LastKnown && age > 30)
            return new(id, 0, age, report.Uncertainty,
                "The observation chain is disconnected and the report is now stale.");
        if (State.Tick - report.Tick > report.FreshnessTicks * 2)
            return new(id, 0, age, report.Uncertainty, "The report is stale beyond its freshness window.");
        if (buyer == Banner.Freehold || !report.PermittedBuyers.Contains((int)buyer))
            return new(id, price, age, report.Uncertainty, "That buyer is not permitted to purchase this report.");
        if (report.Exclusive && report.SoldBuyers.Count > 0 && !report.SoldBuyers.Contains((int)buyer))
            return new(id, price, age, report.Uncertainty, "Exclusive rights were already sold to another buyer.");
        if (report.SoldBuyers.Contains((int)buyer))
            return new(id, price, age, report.Uncertainty, "That buyer already purchased this report version.");
        if (State.Factions.FirstOrDefault(f => f.Banner == buyer) is not { } buyerFaction || buyerFaction.Credits < price)
            return new(id, price, age, report.Uncertainty, "Buyer cannot fund the report.");
        canSell = true;
        return new(id, price, age, report.Uncertainty, null);
    }

    private ActionResult PublishTradeReport(PublishObservationReport cmd)
    {
        if (!Valid(cmd.Sector) || !Charted(cmd.Sector) || !Enum.IsDefined(cmd.Material))
            return ActionResult.Reject("Select a charted sector and valid observation subject.");
        var telemetry = new RelayTelemetry();
        telemetry.Refresh(this);
        var reading = telemetry.Read(cmd.Sector);
        if (!reading.Observed || reading.Source == RelayObservation.None)
            return ActionResult.Reject("No observation of that sector is available to sell.");
        if (cmd.Exclusive && (cmd.Buyer is not { } buyerId || buyerId is Banner.Freehold || !Enum.IsDefined(buyerId)))
            return ActionResult.Reject("Exclusive sale needs a named foreign buyer.");
        var version = (State.TradeReports ?? []).Count(r => r.Sector == cmd.Sector && r.Material == cmd.Material) + 1;
        var uncertainty = Math.Max(0, 100 - reading.Confidence);
        var report = new TradeReport
        {
            Id = ++State.NextReportId, Method = reading.Source.ToString().ToLowerInvariant(), Tick = reading.ObservedAt ?? State.Tick,
            Sector = cmd.Sector, Material = cmd.Material, Confidence = reading.Confidence, Uncertainty = uncertainty,
            Version = version, FreshnessTicks = ReportFreshnessSeconds * TicksPerSecond, Exclusive = cmd.Exclusive,
            ExclusiveBuyer = cmd.Buyer, BasePrice = 40 + reading.Confidence / 4,
            Subject = $"{Catalog.Sector(cmd.Sector).Name} {cmd.Material} deposit / remaining tonnage",
            PermittedBuyers = cmd.Exclusive && cmd.Buyer is { } only ? [(int)only] :
                Catalog.Banners.Where(b => b != Banner.Freehold && Between(Banner.Freehold, b) != Relation.War).Select(b => (int)b).ToList()
        };
        (State.TradeReports ??= []).Add(report);
        return ActionResult.Accept($"Published report {report.Id} v{report.Version} on {report.Subject}: " +
            $"{report.Confidence}% confidence, {uncertainty}% uncertainty, method {report.Method}, freshness {ReportFreshnessSeconds}s.");
    }

    private ActionResult SellTradeReportAction(SellReport cmd)
    {
        var quote = QuoteReportSale(cmd.Id, cmd.Buyer, out var canSell);
        if (!canSell) return ActionResult.Reject(quote.Blocker ?? "Report sale refused.");
        var report = State.TradeReports!.Find(r => r.Id == cmd.Id)!;
        var buyerFaction = State.Factions.First(f => f.Banner == cmd.Buyer);
        buyerFaction.Credits -= quote.Price;
        Of(Banner.Freehold).Credits = checked(Of(Banner.Freehold).Credits + quote.Price);
        RecordEconomy(EconomyEntryKind.FactionActivity, report.Sector, cmd.Buyer, EconomyAccount.Faction,
            EconomyAccount.Faction, quote.Price);
        report.SoldBuyers.Add((int)cmd.Buyer);
        EmitFact(SettlementFactKind.AgreementChanged, $"report:{report.Id}:{cmd.Buyer}",
            $"report:{report.Id}:{cmd.Buyer}:{State.Tick}", actor: Banner.Freehold.ToString(),
            receiver: report.Sector.Value.ToString(), beneficiary: Banner.Freehold, quantity: 1,
            cost: quote.Price, detail: $"buyer={cmd.Buyer};version={report.Version};exclusive={report.Exclusive}");
        return ActionResult.Accept($"Sold report {report.Id} v{report.Version} to {Catalog.Faction(cmd.Buyer).Name} for {quote.Price:N0} cr " +
            $"({quote.AgeSeconds}s old, {quote.Uncertainty}% uncertainty).");
    }

    public string BuyerDecision(Banner buyer, SectorId sector, Material material)
    {
        if (State.TradeReports is { } reports)
        {
            foreach (var report in reports)
                if (report.Sector == sector && report.Material == material && report.SoldBuyers.Contains((int)buyer) &&
                    report.ActedBuyers?.Contains((int)buyer) == true &&
                    State.Tick - report.Tick <= report.FreshnessTicks * 2)
                    return $"Act on verified report {report.Id} v{report.Version}: dispatch scout to {Catalog.Sector(sector).Name}";
        }
        return "No verified lead; wait for an observation or press a paid probe.";
    }

    private ActionResult ActOnTradeReportAction(ActOnReport cmd)
    {
        if (State.TradeReports?.Find(r => r.Id == cmd.Id) is not { } report)
            return ActionResult.Reject("Select a sold report.");
        if (!report.SoldBuyers.Contains((int)cmd.Buyer))
            return ActionResult.Reject("That buyer has not purchased this report.");
        if (State.Tick - report.Tick > report.FreshnessTicks * 2)
            return ActionResult.Reject("The report is too stale to act on.");
        report.ActedBuyers ??= [];
        if (!report.ActedBuyers.Contains((int)cmd.Buyer)) report.ActedBuyers.Add((int)cmd.Buyer);
        return ActionResult.Accept(BuyerDecision(cmd.Buyer, report.Sector, report.Material));
    }

    // ---------- 2F route history and insurance ----------
    public void RecordRouteObservation(SectorId source, SectorId destination, string outcome, int cargoValue, bool escorted = false)
    {
        if (!Valid(source) || !Valid(destination) || source == destination || string.IsNullOrWhiteSpace(outcome)) return;
        var list = State.RouteObservations ??= [];
        list.Add(new RouteObservation
        {
            Tick = State.Tick, Source = source, Destination = destination, Outcome = outcome,
            CargoValue = Math.Max(0, cargoValue), Escorted = escorted
        });
        if (list.Count > MaximumRouteObservations) list.RemoveAt(0);
        if (outcome == "loss" && CountRouteOutcome(source, destination, "loss") >= 2)
        {
            var outstanding = State.EscortRequests?.Any(r => r.Source == source && r.Destination == destination && !r.Fulfilled) == true;
            if (!outstanding && (State.EscortRequests?.Count ?? 0) < 8 &&
                At(source).Port is { Owner: Banner.Freehold } sourcePort && At(destination).Port is { Owner: Banner.Freehold } destPort &&
                sourcePort.Funds >= 60)
            {
                sourcePort.Funds -= 60;
                destPort.Funds += 60;
                (State.EscortRequests ??= []).Add(new EscortRequest
                {
                    Id = ++State.NextEscortRequestId, Source = source, Destination = destination, Bounty = 60,
                    CreatedTick = State.Tick
                });
                Report($"Route protection posting funded for {Catalog.Sector(source).Name}->{Catalog.Sector(destination).Name} (60 cr).", NoticeKind.Alert);
            }
        }
    }

    private int CountRouteOutcome(SectorId source, SectorId destination, string outcome) =>
        State.RouteObservations?.Count(o => o.Source == source && o.Destination == destination && o.Outcome == outcome) ?? 0;

    public RouteRiskReport RouteRisk(SectorId source, SectorId destination)
    {
        var rows = State.RouteObservations?.Where(o => o.Source == source && o.Destination == destination).ToList() ?? [];
        var samples = rows.Count;
        var losses = rows.Count(o => o.Outcome == "loss");
        var delayed = rows.Count(o => o.Outcome == "late");
        var blocked = rows.Count(o => o.Outcome == "blocked");
        var lossPercent = samples == 0 ? 0 : (int)Math.Round(100.0 * losses / samples);
        var uncertainty = samples >= RouteRiskSampleFloor ? Math.Max(5, 60 / samples) : 100;
        var escorted = rows.Count(o => o.Escorted) * 2 >= Math.Max(1, samples);
        var pending = State.EscortRequests?.Any(r => r.Source == source && r.Destination == destination && !r.Fulfilled) == true;
        var guidance = samples == 0 ? "New lane: sample size 0, high uncertainty; use escort or a safer detour." :
            losses >= 2 ? "Repeated losses: fund escort protection or compare a safer detour." :
            delayed > 0 ? "Deliveries have been late: add schedule slack." : "Observed route is stable.";
        return new(source, destination, samples, losses, delayed, blocked, lossPercent, uncertainty,
            escorted, guidance, pending);
    }

    public InsuranceQuote QuoteInsurance(ShipId shipId, int declaredValue, InsuranceCause cause)
    {
        if (Find(shipId) is not { Alive: true } ship || ship.Freight is not { } freight)
            return new(0, 0, 0, 0, 0, 0, "Bind insurance to an active freight manifest.");
        if (declaredValue is < 1 or > 3000 || !Enum.IsDefined(cause))
            return new(0, 0, 0, 0, 0, 0, "Choose 1–3000 cr declared value and a valid cause.");
        if (State.InsurancePolicies?.Any(p => p.Active && p.Freight == freight.Id) == true)
            return new(0, 0, 0, 0, 0, 0, "This manifest already has an active policy.");
        var risk = RouteRisk(freight.Terms.Supplier, freight.Terms.Destination);
        var rate = 4 + risk.ObservedLossPercent * 2 + risk.UncertaintyPercent / 20;
        if (cause == InsuranceCause.Piracy) rate += 2;
        if (cause == InsuranceCause.LateDelivery) rate += 1;
        var premium = Math.Max(6, declaredValue * rate / 100);
        var deductible = Math.Max(1, declaredValue / 10);
        var cover = Math.Max(0, Math.Min(declaredValue - deductible, State.InsuranceReserve + premium));
        string? blocker = null;
        if (Of(ship.Banner).Credits < premium) blocker = $"Insurance premium needs {premium:N0} cr.";
        return new(premium, deductible, cover, risk.ObservedLossPercent, risk.Samples, risk.UncertaintyPercent, blocker);
    }

    private ActionResult BindInsuranceAction(BindInsurance cmd)
    {
        var quote = QuoteInsurance(cmd.Ship, cmd.DeclaredValue, cmd.Cause);
        if (quote.Blocker is { } blocker) return ActionResult.Reject(blocker);
        var ship = Find(cmd.Ship)!;
        var freight = ship.Freight!;
        Of(ship.Banner).Credits -= quote.Premium;
        State.InsuranceReserve = checked(State.InsuranceReserve + quote.Premium);
        RecordEconomy(EconomyEntryKind.Services, freight.Terms.Destination, ship.Banner, EconomyAccount.Faction,
            EconomyAccount.Exchange, quote.Premium);
        var policy = new InsurancePolicy
        {
            Id = ++State.NextPolicyId, Ship = ship.Id, Freight = freight.Id, Beneficiary = ship.Banner,
            DeclaredValue = cmd.DeclaredValue, Premium = quote.Premium, Deductible = quote.Deductible,
            Cause = cmd.Cause, BoundTick = State.Tick, Active = true
        };
        (State.InsurancePolicies ??= []).Add(policy);
        return ActionResult.Accept($"Policy {policy.Id} bound to freight #{freight.Id.Value} · {policy.DeclaredValue} cr declared, " +
            $"{policy.Deductible} cr deductible, premium {policy.Premium} cr, cover up to {quote.MaximumCover} cr.");
    }

    private ActionResult SettleInsuranceRecoveryAction(RecoverInsuredProperty cmd)
    {
        var policy = State.InsurancePolicies?.LastOrDefault(p => p.Ship == cmd.Ship && p.Claimed);
        if (policy is null) return ActionResult.Reject("No settled policy exists for that vessel to adjust.");
        if (cmd.Value <= 0) return ActionResult.Reject("Recovered value must be positive.");
        var remaining = policy.Paid - policy.Recovered;
        if (remaining <= 0) return ActionResult.Reject("This claim is already fully recovered.");
        var claw = Math.Min(remaining, Math.Min(cmd.Value, Math.Max(0, Of(policy.Beneficiary).Credits)));
        if (claw <= 0) return ActionResult.Reject("Beneficiary has no credits to return against the claim.");
        Of(policy.Beneficiary).Credits -= claw;
        State.InsuranceReserve = checked(State.InsuranceReserve + claw);
        policy.Recovered += claw;
        policy.Note = $"Recovered property settled {claw} cr against claim.";
        RecordEconomy(EconomyEntryKind.FreightRelease, Catalog.Home, policy.Beneficiary, EconomyAccount.Faction,
            EconomyAccount.Escrow, claw);
        EmitFact(SettlementFactKind.AgreementChanged, $"policy:{policy.Id}:recovery", $"policy:{policy.Id}:recovery:{State.Tick}",
            actor: policy.Beneficiary.ToString(), receiver: Catalog.Home.Value.ToString(), beneficiary: policy.Beneficiary,
            cost: claw, detail: $"policy={policy.Id};recovery={claw}");
        return ActionResult.Accept($"Recovered property settled {claw:N0} cr against policy {policy.Id}.");
    }

    internal void StepCommercialSystems()
    {
        StepAgreements();
        StepInsurance();
    }

    private void StepInsurance()
    {
        if (State.InsurancePolicies is not { Count: > 0 } policies) return;
        foreach (var policy in policies)
        {
            if (!policy.Active) continue;
            if (Find(policy.Ship) is { } ship && ship.Freight?.Id == policy.Freight) continue;
            var receipt = Find(policy.Ship)?.LastFreight;
            if (receipt is null || receipt.Id != policy.Freight)
            {
                if (Find(policy.Ship) is not { Alive: true } && policy.Active)
                {
                    // Lost hull without a receipt is still a covered total loss when the cause matches.
                }
                else continue;
            }
            var outcome = receipt?.Outcome;
            var covered = policy.Cause switch
            {
                InsuranceCause.HullLoss => outcome == FreightOutcome.VesselLost || Find(policy.Ship) is not { Alive: true },
                InsuranceCause.Piracy => outcome == FreightOutcome.AccessLost,
                InsuranceCause.LateDelivery => outcome == FreightOutcome.Expired,
                _ => false
            };
            policy.Active = false;
            if (!covered)
            {
                policy.Note = $"Closed without claim ({outcome?.ToString() ?? "no covered event"}).";
                continue;
            }
            if (policy.Claimed) { policy.Note = "Duplicate loss rejected."; continue; }
            policy.Claimed = true;
            var payout = Math.Min(State.InsuranceReserve, Math.Max(0, policy.DeclaredValue - policy.Deductible));
            if (payout > 0)
            {
                State.InsuranceReserve -= payout;
                Of(policy.Beneficiary).Credits = checked(Of(policy.Beneficiary).Credits + payout);
                RecordEconomy(EconomyEntryKind.FreightRelease, Catalog.Home, policy.Beneficiary, EconomyAccount.Escrow,
                    EconomyAccount.Faction, payout);
            }
            policy.Paid = payout;
            policy.Note = $"Verified {policy.Cause} loss; paid {payout} cr once.";
            EmitFact(SettlementFactKind.AgreementChanged, $"policy:{policy.Id}", $"policy:{policy.Id}:claim:{State.Tick}",
                actor: policy.Beneficiary.ToString(), receiver: Catalog.Home.Value.ToString(), beneficiary: policy.Beneficiary,
                cost: payout, detail: $"policy={policy.Id};cause={policy.Cause};paid={payout}");
        }
    }

    internal static bool ValidCommercialSystems(CampaignState state)
    {
        if (state.NextAgreementId < 0 || state.NextReportId < 0 || state.NextPolicyId < 0 || state.NextEscortRequestId < 0 ||
            state.InsuranceReserve < 0) return false;
        if (state.Agreements is { } agreements)
        {
            if (agreements.Count > 32 || agreements.Any(a => a is null || a.Id <= 0 || a.Id > state.NextAgreementId ||
                !Valid(a.Supplier) || !Valid(a.Destination) || a.Supplier == a.Destination || !Enum.IsDefined(a.Material) ||
                a.Units is < 1 or > 24 || a.PricePerUnit is < 1 or > 250 || a.PeriodTicks <= 0 ||
                a.PeriodsTotal is < 1 or > 12 || a.PeriodsBooked is < 0 || a.PeriodsBooked > a.PeriodsTotal ||
                a.LastOpportunityId < 0 || a.CreatedTick < 0 || a.CreatedTick > state.Tick || a.Note is { Length: > 160 })) return false;
        }
        if (state.TradeReports is { } reports)
        {
            if (reports.Count > 128) return false;
            foreach (var r in reports)
                if (r is null || r.Id <= 0 || r.Id > state.NextReportId || !Valid(r.Sector) || !Enum.IsDefined(r.Material) ||
                    r.Confidence is < 0 or > 100 || r.Uncertainty is < 0 or > 100 || r.Version <= 0 ||
                    r.Tick < 0 || r.Tick > state.Tick || r.FreshnessTicks <= 0 || r.BasePrice <= 0 ||
                    r.PermittedBuyers is null || r.SoldBuyers is null || r.Author.Length > 80 || r.Method.Length > 32 ||
                    r.Subject.Length > 200 || r.PermittedBuyers.Any(b => b < 0 || b >= 4) ||
                    r.SoldBuyers.Any(b => !r.PermittedBuyers.Contains(b)) || r.ActedBuyers?.Any(b => !r.SoldBuyers.Contains(b)) == true ||
                    r.Exclusive && r.SoldBuyers.Count > 1) return false;
        }
        if (state.InsurancePolicies is { } policies)
        {
            if (policies.Count > 128) return false;
            var ids = new HashSet<int>();
            foreach (var p in policies)
                if (p is null || p.Id <= 0 || p.Id > state.NextPolicyId || !ids.Add(p.Id) || !Enum.IsDefined(p.Cause) ||
                    p.Ship.Value <= 0 || p.Freight.Value <= 0 || !Enum.IsDefined(p.Beneficiary) ||
                    p.DeclaredValue is < 1 or > 3000 || p.Premium < 0 || p.Deductible < 0 || p.Paid < 0 || p.Recovered < 0 ||
                    p.Recovered > p.Paid || p.BoundTick < 0 || p.BoundTick > state.Tick || p.Note is { Length: > 160 }) return false;
        }
        if (state.RouteObservations is { } observations)
        {
            if (observations.Count > MaximumRouteObservations) return false;
            foreach (var o in observations)
                if (o is null || !Valid(o.Source) || !Valid(o.Destination) || o.Source == o.Destination ||
                    o.Tick < 0 || o.Tick > state.Tick || o.CargoValue < 0 ||
                    o.Outcome is not ("safe" or "loss" or "late" or "blocked" or "departed")) return false;
        }
        if (state.EscortRequests is { } requests)
        {
            if (requests.Count > 32 || requests.Any(r => r is null || r.Id <= 0 || r.Id > state.NextEscortRequestId ||
                !Valid(r.Source) || !Valid(r.Destination) || r.Bounty < 1 || r.CreatedTick < 0 || r.CreatedTick > state.Tick))
                return false;
        }
        return true;
    }
}

using System.Text.Json.Serialization;

namespace FarClaim.Core;

// ---------------------------------------------------------------------------
// Phase 2 completion systems. All types are prefixed P2 so they never collide
// with the existing SupplyOpportunity / SupplyAgreement / TradeReport /
// InsurancePolicy records. State additions are written with WhenWritingNull
// for references and WhenWritingDefault for value fields, so a campaign that
// never touches these systems serialises exactly as before.
// ---------------------------------------------------------------------------

public enum P2ObligationStatus { Open, Accepted, Guaranteed, Filled, Expired, Cancelled, Solved, Released }
public enum P2ReleaseCause { None, Filled, Expired, PlayerCancelled, SponsorChangedCourse, SolvedByOther, DamagedStock, Capture, AccessLost }
public enum P2RivalPhase { ToSupplier, Loaded, Done, Failed }

public sealed class P2ReliefObligation
{
    public int Id { get; set; }
    public int Episode { get; set; }
    public string CauseKey { get; set; } = "";
    public Banner Sponsor { get; set; }
    public Banner Payer { get; set; }
    public string PayerAccount { get; set; } = "Freehold treasury";
    public SectorId Beneficiary { get; set; }
    public Material Material { get; set; }
    public int Units { get; set; }
    public int UnitsReserved { get; set; }
    public int UnitsFilled { get; set; }
    public int RivalUnits { get; set; }
    public int RewardPerUnit { get; set; }
    public int HeldCredits { get; set; }
    public int CancellationPerUnit { get; set; }
    public int Revision { get; set; }
    public long CreatedTick { get; set; }
    public long DeadlineTick { get; set; }
    public long ClosedTick { get; set; }
    public P2ObligationStatus Status { get; set; }
    public P2ReleaseCause ReleaseCause { get; set; }
    public int Urgency { get; set; }
    public bool Guaranteed { get; set; }
    public bool Loaded { get; set; }
    public bool RivalAttempted { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public ShipId? Carrier { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Solver { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Evidence { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Objective { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? CompletionTest { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Consequences { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ReleaseNote { get; set; }
}

public sealed class P2RivalRelief
{
    public int Id { get; set; }
    public int ObligationId { get; set; }
    public ShipId Carrier { get; set; }
    public Banner Banner { get; set; }
    public SectorId Supplier { get; set; }
    public SectorId Destination { get; set; }
    public Material Material { get; set; }
    public int Units { get; set; }
    public int Cost { get; set; }
    public P2RivalPhase Phase { get; set; }
    public long DispatchedTick { get; set; }
    public long PickupTick { get; set; }
    public long DeliveryTick { get; set; }
    public long LastStepTick { get; set; }
    public long ClosedTick { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Note { get; set; }
}

public readonly record struct P2ObligationQuote(int Id, int Revision, int UnitsAvailable, int RewardPerUnit,
    int TotalReward, int HeldCredits, string Payer, SectorId Beneficiary, long DeadlineTick, int RemainingNeed,
    long QuotedTick, int CancellationPerUnit, string CancellationRule, string? Blocker);

public readonly record struct P2CharterRow(string Kind, int Id, string Title, string WhoPays, string WhyNow,
    int TimeRemainingSeconds, string Alternatives, string Disruption, string Link);

public sealed partial class CampaignState
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int NextP2Id { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<P2ReliefObligation>? P2Obligations { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<P2RivalRelief>? P2RivalReliefs { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<string, int>? P2Episodes { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public long P2LastReliefScanTick { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public long P2LastFactId { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int P2ReliefOfferCount { get; set; }
}

public sealed partial class Campaign
{
    public const int P2OpenThreshold = 5;
    public const int P2ClearThreshold = 1;
    public const long P2QuoteValidityTicks = 10L * TicksPerSecond;
    public const long P2ObligationDeadlineTicks = 180L * TicksPerSecond;
    private const int ReliefHistoryLimit = 256;
    public const long P2ObligationQuietTicks = 30L * TicksPerSecond;
    public const int P2MaximumOffersPerSponsor = 4;
    public const int P2CancellationPerUnit = 4;

    private int P2NextId() => ++State.NextP2Id;

    private static int P2BasePrice(Material material) => material switch
    {
        Material.Alloy => 22, Material.Cells => 14, Material.Ore => 8, Material.Ice => 6, _ => 10
    };

    public P2ReliefObligation? P2FindObligation(int id) => State.P2Obligations?.Find(o => o.Id == id);

    public IReadOnlyList<P2ReliefObligation> P2OpenObligations() =>
        (State.P2Obligations ?? []).Where(o => o.Status is P2ObligationStatus.Open or P2ObligationStatus.Accepted or P2ObligationStatus.Guaranteed)
            .OrderByDescending(o => o.Urgency).ThenBy(o => o.CreatedTick).ThenBy(o => o.Id).ToList();

    public IReadOnlyList<P2RivalRelief> P2RivalJobs() => State.P2RivalReliefs ?? (IReadOnlyList<P2RivalRelief>)[];

    private int P2RemainingUnits(P2ReliefObligation item) =>
        Math.Max(0, item.Units - item.UnitsReserved - item.UnitsFilled - item.RivalUnits);

    // ---------- 2A: detect needs, quote and fund a single obligation ----------

    public void P2ScanReliefOffers()
    {
        var list = State.P2Obligations ??= [];
        var episodes = State.P2Episodes ??= [];
        var open = list.Where(o => o.Status is P2ObligationStatus.Open or P2ObligationStatus.Accepted or P2ObligationStatus.Guaranteed).ToList();
        var sponsorOpen = 0;
        for (var oi = 0; oi < open.Count; oi++)
            if (open[oi].Sponsor == Banner.Freehold) sponsorOpen++;
        if (sponsorOpen >= P2MaximumOffersPerSponsor || open.Count >= P2MaximumOffersPerSponsor * 3) return;
        var sectorNeeds = new List<(int Need, int Id, Sector Sector)>(State.Sectors.Count);
        foreach (var sector in State.Sectors)
        {
            if (sector.Port is null) continue;
            var needNow = CurrentRelayCellNeed(sector.Id);
            if (needNow >= P2OpenThreshold) sectorNeeds.Add((needNow, sector.Id.Value, sector));
        }
        sectorNeeds.Sort(static (a, b) => a.Need != b.Need ? b.Need.CompareTo(a.Need) : a.Id.CompareTo(b.Id));
        foreach (var (need, _, sector) in sectorNeeds)
        {
            var key = $"relay-cells:{sector.Id.Value}";
            if (open.Any(o => o.CauseKey == key)) continue;
            if (list.Any(o => o.CauseKey == key && o.Status is P2ObligationStatus.Filled or P2ObligationStatus.Solved &&
                State.Tick - o.ClosedTick < P2ObligationQuietTicks)) continue;
            if (open.Count(o => o.Sponsor == Banner.Freehold) >= P2MaximumOffersPerSponsor) continue;
            if (open.Count >= P2MaximumOffersPerSponsor * 3) continue;
            // Long-running relief scans must stay inside the save format's limit.
            // Keep active contracts, rival references and the anti-repeat window.
            if (list.Count >= ReliefHistoryLimit)
            {
                var retired = list.FindIndex(o => o.HeldCredits == 0 &&
                    o.Status is not (P2ObligationStatus.Open or P2ObligationStatus.Accepted or P2ObligationStatus.Guaranteed) &&
                    State.Tick - o.ClosedTick >= P2ObligationQuietTicks &&
                    State.P2RivalReliefs?.Any(job => job.ObligationId == o.Id) != true);
                if (retired < 0) return;
                list.RemoveAt(retired);
            }
            var episode = episodes.GetValueOrDefault(key) + 1;
            episodes[key] = episode;
            var units = Math.Min(12, need);
            var reward = OpportunityRewardPerUnit + Math.Min(6, need / 3);
            var item = new P2ReliefObligation
            {
                Id = P2NextId(), Episode = episode, CauseKey = key, Sponsor = Banner.Freehold, Payer = Banner.Freehold,
                PayerAccount = "Freehold treasury", Beneficiary = sector.Id, Material = Material.Cells,
                Units = units, RewardPerUnit = reward, CancellationPerUnit = P2CancellationPerUnit,
                Revision = 1, CreatedTick = State.Tick, DeadlineTick = State.Tick + P2ObligationDeadlineTicks,
                Status = P2ObligationStatus.Open, Urgency = need * 10,
                Evidence = "SupplyForecast relay stocks below reserve",
                Objective = $"Deliver {units} t Cells to {Spec(sector.Id).Name}",
                CompletionTest = $"Verified delivery of {units} t Cells into the depot",
                Consequences = $"Sponsor pays {reward} cr/t on verified delivery; guaranteed loaded loads pay {P2CancellationPerUnit} cr/t if the sponsor changes course"
            };
            list.Add(item);
            open.Add(item);
            State.P2ReliefOfferCount++;
            EmitFact(SettlementFactKind.AccessChanged, $"p2:obl:{item.Id}", $"p2:obl:{item.Id}:open:{State.Tick}",
                actor: Banner.Freehold.ToString(), receiver: sector.Id.Value.ToString(), beneficiary: Banner.Freehold,
                quantity: units, detail: $"cause={key};episode={episode};urgency={item.Urgency};threshold={P2OpenThreshold}/{P2ClearThreshold}");
        }
    }

    public P2ObligationQuote P2QuoteObligation(int id)
    {
        if (P2FindObligation(id) is not { } item)
            return new(id, 0, 0, 0, 0, 0, "Freehold treasury", default, 0, 0, State.Tick, P2CancellationPerUnit,
                "No obligation selected.", "Select an active supply obligation.");
        var available = P2RemainingUnits(item);
        var need = CurrentRelayCellNeed(item.Beneficiary);
        string? blocker = item.Status switch
        {
            P2ObligationStatus.Open or P2ObligationStatus.Accepted => null,
            _ => $"This obligation is {item.Status.ToString().ToLowerInvariant()} ({item.ReleaseCause})."
        };
        if (blocker is null && State.Tick >= item.DeadlineTick) blocker = "The obligation deadline has passed.";
        if (blocker is null && available == 0) blocker = "The shortfall is already fully reserved or solved.";
        if (blocker is null && item.Status == P2ObligationStatus.Open && need <= P2ClearThreshold && item.UnitsFilled < item.Units)
            blocker = "The shortfall was already resolved.";
        if (blocker is null && item.Status == P2ObligationStatus.Open && AvailableCapacity(item.Beneficiary, false) < Math.Min(available, 6))
            blocker = "Receiving depot capacity is full.";
        var total = available * item.RewardPerUnit;
        if (blocker is null && Of(item.Payer).Credits < total && item.HeldCredits == 0)
            blocker = $"Sponsor needs {total:N0} cr for this lot.";
        return new(item.Id, item.Revision, available, item.RewardPerUnit, total, item.HeldCredits,
            $"{item.Payer} {item.PayerAccount}", item.Beneficiary, item.DeadlineTick, need, State.Tick,
            item.CancellationPerUnit,
            $"Guaranteed loaded load: sponsor pays {item.CancellationPerUnit} cr/t if the sponsor changes course; player cancellation before loading releases the hold.",
            blocker);
    }

    public ActionResult P2AcceptObligation(int id, int revision, int units, long quotedTick, ShipId? carrier = null)
    {
        if (P2FindObligation(id) is not { } item) return ActionResult.Reject("Select an active supply obligation.");
        if (revision != item.Revision)
            return ActionResult.Reject("The obligation terms changed. Review the revised quote.");
        if (quotedTick <= 0 || State.Tick - quotedTick > P2QuoteValidityTicks)
            return ActionResult.Reject("The quote is late; request a fresh quote before accepting.");
        var quote = P2QuoteObligation(id);
        if (quote.Blocker is { } blocker) return ActionResult.Reject(blocker);
        if (units <= 0 || units > quote.UnitsAvailable)
            return ActionResult.Reject($"Choose 1 to {quote.UnitsAvailable} unreserved tonnes.");
        if (State.Tick >= item.DeadlineTick) return ActionResult.Reject("The obligation deadline has passed.");
        var hold = units * item.RewardPerUnit;
        if (Of(item.Payer).Credits < hold)
            return ActionResult.Reject($"Sponsor needs {hold:N0} cr.");
        if (carrier is { } chosen && (Find(chosen) is not { Alive: true } ship || ship.Banner != Banner.Freehold))
            return ActionResult.Reject("Select a living Freehold carrier.");
        Of(item.Payer).Credits = checked(Of(item.Payer).Credits - hold);
        item.HeldCredits = checked(item.HeldCredits + hold);
        item.UnitsReserved = checked(item.UnitsReserved + units);
        item.Status = P2ObligationStatus.Accepted;
        item.Revision++;
        if (carrier is { } assigned) item.Carrier = assigned;
        RecordEconomy(EconomyEntryKind.FreightReservation, item.Beneficiary, item.Payer, EconomyAccount.Faction,
            EconomyAccount.Escrow, hold);
        EmitFact(SettlementFactKind.AgreementChanged, $"p2:obl:{item.Id}", $"p2:obl:{item.Id}:accept:{State.Tick}:{item.Revision}",
            actor: item.Payer.ToString(), receiver: item.Beneficiary.Value.ToString(), beneficiary: item.Payer,
            quantity: units, cost: hold, detail: $"quoted={quotedTick};cancellation={item.CancellationPerUnit}");
        return ActionResult.Accept($"Accepted obligation {item.Id}: {units} t {item.Material} reserved, {hold:N0} cr held by " +
            $"{item.PayerAccount} for verified delivery to {Spec(item.Beneficiary).Name}. Cancellation rule: " +
            $"{item.CancellationPerUnit} cr/t if a guaranteed loaded load is changed by the sponsor.");
    }

    private void P2ReleaseObligationHold(P2ReliefObligation item, string reason)
    {
        if (item.HeldCredits <= 0) return;
        var refund = item.HeldCredits;
        item.HeldCredits = 0;
        Of(item.Payer).Credits = checked(Of(item.Payer).Credits + refund);
        RecordEconomy(EconomyEntryKind.FreightRelease, item.Beneficiary, item.Payer, EconomyAccount.Escrow,
            EconomyAccount.Faction, refund);
        item.ReleaseNote = $"{reason}: released {refund} cr once at tick {State.Tick}";
    }

    public ActionResult P2CancelObligation(int id)
    {
        if (P2FindObligation(id) is not { } item) return ActionResult.Reject("Select an active supply obligation.");
        if (item.Status is not (P2ObligationStatus.Open or P2ObligationStatus.Accepted))
            return ActionResult.Reject("That obligation is already closed.");
        P2ReleaseObligationHold(item, "Cancelled");
        item.Status = P2ObligationStatus.Cancelled;
        item.ReleaseCause = P2ReleaseCause.PlayerCancelled;
        item.ClosedTick = State.Tick;
        item.Revision++;
        EmitFact(SettlementFactKind.AgreementChanged, $"p2:obl:{item.Id}", $"p2:obl:{item.Id}:cancel:{State.Tick}",
            actor: item.Payer.ToString(), receiver: item.Beneficiary.Value.ToString(), beneficiary: item.Payer,
            quantity: item.UnitsReserved, cost: item.HeldCredits, detail: "obligation=cancelled");
        return ActionResult.Accept($"Obligation {item.Id} cancelled; held sponsor funds released once.");
    }

    public ActionResult P2MarkGuaranteedLoaded(int id, ShipId shipId)
    {
        if (P2FindObligation(id) is not { } item) return ActionResult.Reject("Select an accepted obligation.");
        if (item.Status != P2ObligationStatus.Accepted)
            return ActionResult.Reject("Only an accepted obligation can be guaranteed loaded.");
        if (Find(shipId) is not { Alive: true, Banner: Banner.Freehold } ship)
            return ActionResult.Reject("Select a living Freehold carrier.");
        var reserved = item.UnitsReserved;
        if (reserved <= 0) return ActionResult.Reject("There are no reserved tonnes to guarantee.");
        if (ship.Cargo[item.Material] < reserved)
            return ActionResult.Reject($"The carrier must load {reserved} t {item.Material} before the load is guaranteed.");
        item.Guaranteed = true;
        item.Loaded = true;
        item.Carrier = ship.Id;
        item.Status = P2ObligationStatus.Guaranteed;
        item.Revision++;
        return ActionResult.Accept($"Obligation {item.Id} guaranteed loaded aboard {ship.Name}: {reserved} t {item.Material}. " +
            $"Sponsor cancellation costs {item.UnitsReserved * item.CancellationPerUnit} cr; cargo stays physically aboard.");
    }

    public ActionResult P2SponsorChangeCourse(int id)
    {
        if (P2FindObligation(id) is not { } item) return ActionResult.Reject("Select an accepted obligation.");
        if (item.Status is not (P2ObligationStatus.Accepted or P2ObligationStatus.Guaranteed))
            return ActionResult.Reject("Only an accepted or guaranteed obligation can be cancelled by the sponsor.");
        if (!item.Guaranteed || !item.Loaded)
        {
            P2ReleaseObligationHold(item, "Sponsor changed course");
            item.Status = P2ObligationStatus.Cancelled;
            item.ReleaseCause = P2ReleaseCause.SponsorChangedCourse;
            item.ClosedTick = State.Tick;
            item.Revision++;
            return ActionResult.Accept($"Sponsor changed course on unloaded obligation {item.Id}; hold released once, no cancellation cost.");
        }
        var cost = Math.Min(item.HeldCredits, item.UnitsReserved * item.CancellationPerUnit);
        var carrier = item.Carrier is { } cid ? Find(cid) : null;
        var beneficiary = carrier?.Banner ?? Banner.Freehold;
        if (cost > 0)
        {
            item.HeldCredits -= cost;
            Of(beneficiary).Credits = checked(Of(beneficiary).Credits + cost);
            RecordEconomy(EconomyEntryKind.FreightRelease, item.Beneficiary, beneficiary, EconomyAccount.Escrow,
                EconomyAccount.Faction, cost);
        }
        P2ReleaseObligationHold(item, "Cancellation balance");
        item.Status = P2ObligationStatus.Cancelled;
        item.ReleaseCause = P2ReleaseCause.SponsorChangedCourse;
        item.ClosedTick = State.Tick;
        item.Revision++;
        EmitFact(SettlementFactKind.AgreementChanged, $"p2:obl:{item.Id}", $"p2:obl:{item.Id}:sponsor-course:{State.Tick}",
            actor: item.Payer.ToString(), receiver: beneficiary.ToString(), beneficiary: beneficiary,
            quantity: item.UnitsReserved, cost: cost,
            detail: $"guaranteed=true;cancellation={cost};cargo_stays_aboard={item.Loaded}");
        return ActionResult.Accept($"Sponsor changed course on guaranteed load {item.Id}: paid agreed cancellation cost " +
            $"{cost:N0} cr to carrier {beneficiary}; remaining hold released once. Loaded cargo stays physically aboard.");
    }

    public IReadOnlyList<P2CharterRow> P2CharterOffice()
    {
        var rows = new List<P2CharterRow>();
        foreach (var branch in Enum.GetValues<Branch>())
        {
            var summary = CompanySummary(branch);
            if (summary.VerifiedServices <= 0) continue;
            rows.Add(new("Permanent", (int)branch, $"{branch} record: {summary.VerifiedServices} verified services",
                "No ongoing payer", $"Lifetime evidence: {summary.LastExample ?? "settled services"}", -1,
                "Recognition continues after decline or exit", "None; permanent milestone", $"company:{branch}"));
        }
        foreach (var agreement in State.P2RepeatAgreements ?? [])
        {
            if (!agreement.Active) continue;
            var remainingSeconds = (int)Math.Max(0, (agreement.NextDueTick - State.Tick) / TicksPerSecond);
            var conflict = P2AgreementDisruption(agreement);
            rows.Add(new("Repeatable", agreement.Id,
                $"Repeat supply #{agreement.Id}: {agreement.TrancheUnits} t {agreement.Material} every {agreement.FrequencyTicks / TicksPerSecond}s",
                $"{agreement.Payer} treasury ({agreement.TrancheUnits * agreement.PricePerUnit} cr/tranche)",
                $"Next tranche due in {remainingSeconds}s; {agreement.PeriodsTotal - agreement.PeriodsScheduled} future tranches",
                remainingSeconds, "Substitute source, replacement carrier, renegotiate or terminate with penalty",
                conflict, $"agreement:{agreement.Id}"));
        }
        foreach (var item in P2OpenObligations())
        {
            var remaining = (int)Math.Max(0, (item.DeadlineTick - State.Tick) / TicksPerSecond);
            var disruption = item.UnitsReserved > 0
                ? $"Holds {item.HeldCredits} cr and {item.UnitsReserved} t reservation at {Spec(item.Beneficiary).Name}"
                : $"Reserves {P2RemainingUnits(item)} t of shortfall; competing carriers lose unreserved tonnes";
            rows.Add(new("Active", item.Id,
                $"Obligation #{item.Id}: {(item.Objective ?? $"{item.Units} t {item.Material} relief")} ({item.Status})",
                $"{item.Payer} {item.PayerAccount}", $"{item.Evidence}; deadline in {remaining}s", remaining,
                item.CancellationPerUnit > 0 ? "Use another carrier, rival relief or cancel before guarantee" : "Rival relief or reassignment",
                disruption, item.Carrier is { } carrier ? $"shipment:{carrier.Value}" : $"obligation:{item.Id}"));
        }
        return rows.OrderBy(r => r.Kind == "Permanent" ? 0 : r.Kind == "Repeatable" ? 1 : 2)
            .ThenBy(r => r.TimeRemainingSeconds < 0 ? int.MaxValue : r.TimeRemainingSeconds).ThenBy(r => r.Id).ToList();
    }

    // ---------- 2A rival relief with real travel and cost ----------

    public ActionResult P2DispatchRivalRelief(int obligationId, Banner? rival = null)
    {
        if (P2FindObligation(obligationId) is not { } item) return ActionResult.Reject("Select an open obligation.");
        if (item.Status != P2ObligationStatus.Open)
            return ActionResult.Reject("Only an unaccepted obligation can be solved by a rival carrier.");
        if (item.RivalAttempted)
            return ActionResult.Reject("A rival relief attempt already ran for this episode.");
        if (item.UnitsReserved > 0 || item.UnitsFilled > 0)
            return ActionResult.Reject("The shortfall is already accepted by a player carrier.");
        if (TryP2DispatchRival(item, rival) is { } job)
            return ActionResult.Accept($"Rival {Catalog.Faction(job.Banner).Name} dispatched {Find(job.Carrier)?.Name ?? "carrier"} " +
                $"from {Spec(job.Supplier).Name} to {Spec(job.Destination).Name}: {job.Units} t, " +
                $"cost {job.Cost} cr, pickup in {Math.Max(0, (job.PickupTick - State.Tick) / TicksPerSecond)}s, " +
                $"delivery in {Math.Max(0, (job.DeliveryTick - State.Tick) / TicksPerSecond)}s.");
        return ActionResult.Reject("No capable rival carrier, accessible supplier stock or route can solve this obligation.");
    }

    private P2RivalRelief? TryP2DispatchRival(P2ReliefObligation item, Banner? only)
    {
        var units = P2RemainingUnits(item);
        if (units <= 0) return null;
        var rivals = only is { } one ? new[] { one } : new[] { Banner.Meridian, Banner.Cinder, Banner.Vesper };
        P2RivalRelief? best = null;
        var bestScore = int.MaxValue;
        foreach (var banner in rivals)
        {
            if (banner == Banner.Freehold || !Enum.IsDefined(banner)) continue;
            var faction = State.Factions.FirstOrDefault(f => f.Banner == banner);
            if (faction is null) continue;
            foreach (var ship in State.Ships)
            {
                if (!ship.Alive || ship.Banner != banner || ship.TransitSeconds > 0 || ship.Crew < ship.RequiredCrew ||
                    ship.Capacity < units || ship.Freight is not null || ship.Shipment is not null ||
                    ship.Posting is not null || ship.Withdrawal is not null) continue;
                if (!FindLane(ship.Sector, item.Beneficiary, banner, false, out _, out _)) continue;
                foreach (var source in State.Sectors)
                {
                    if (source.Id == item.Beneficiary || source.Port is not { } port || !Accessible(banner, source.Id)) continue;
                    var stock = port.MarketStock[item.Material];
                    if (stock < units) continue;
                    if (!FindLane(ship.Sector, source.Id, banner, false, out _, out var h1) ||
                        !FindLane(source.Id, item.Beneficiary, banner, false, out _, out var h2)) continue;
                    var purchase = P2BasePrice(item.Material) * units;
                    var fuel = (h1 + h2) * 4;
                    var total = purchase + fuel + 30;
                    if (faction.Credits < total) continue;
                    var travel = Math.Max(4, LaneTravelSeconds(ship));
                    var pickupTick = State.Tick + (long)h1 * travel * TicksPerSecond;
                    var deliveryTick = pickupTick + (long)h2 * travel * TicksPerSecond;
                    if (deliveryTick > item.DeadlineTick) continue;
                    var score = h1 + h2;
                    if (best is not null && score >= bestScore) continue;
                    bestScore = score;
                    best = new P2RivalRelief
                    {
                        Id = P2NextId(), ObligationId = item.Id, Carrier = ship.Id, Banner = banner,
                        Supplier = source.Id, Destination = item.Beneficiary, Material = item.Material,
                        Units = units, Cost = total, Phase = P2RivalPhase.ToSupplier, DispatchedTick = State.Tick,
                        PickupTick = pickupTick, DeliveryTick = deliveryTick, LastStepTick = State.Tick,
                        Note = $"purchase {purchase}; fuel {fuel}; wage 30"
                    };
                    break;
                }
                if (best is not null && bestScore <= 2) break;
            }
        }
        if (best is null) return null;
        // Reserve the actual supplier stock and charge the rival once, after the best candidate is chosen.
        var chosenCarrier = Find(best.Carrier);
        var chosenFaction = State.Factions.First(f => f.Banner == best.Banner);
        if (chosenCarrier is null || chosenFaction is null || At(best.Supplier).Port is not { } chosenSupplier ||
            chosenSupplier.MarketStock[item.Material] < units || chosenFaction.Credits < best.Cost)
            return null;
        var buy = P2BasePrice(item.Material) * units;
        var rest = best.Cost - buy;
        chosenSupplier.MarketStock = chosenSupplier.MarketStock.Add(item.Material, -units);
        RecordStockFlow(chosenSupplier, item.Material, StockPool.Exchange, -units);
        chosenFaction.Credits -= best.Cost;
        chosenSupplier.Funds = checked(chosenSupplier.Funds + buy);
        if (At(best.Destination).Port is { } destinationPort)
            destinationPort.Funds = checked(destinationPort.Funds + rest);
        chosenCarrier.Cargo = chosenCarrier.Cargo.Add(item.Material, units);
        item.RivalAttempted = true;
        (State.P2RivalReliefs ??= []).Add(best);
        EmitFact(SettlementFactKind.AgreementChanged, $"p2:rival:{best.Id}", $"p2:rival:{best.Id}:dispatch:{State.Tick}",
            actor: best.Banner.ToString(), receiver: best.Destination.Value.ToString(), beneficiary: best.Banner,
            quantity: units, cost: best.Cost, ship: best.Carrier, origin: best.Supplier, destination: best.Destination,
            material: item.Material, detail: "rival_relief=dispatched");
        return best;
    }

    private void StepP2RivalRelief()
    {
        if (State.P2RivalReliefs is not { Count: > 0 } jobs) return;
        foreach (var job in jobs)
        {
            if (job.Phase is P2RivalPhase.Done or P2RivalPhase.Failed) continue;
            if (State.Tick - job.LastStepTick < TicksPerSecond) continue;
            job.LastStepTick = State.Tick;
            var obligation = P2FindObligation(job.ObligationId);
            if (Find(job.Carrier) is not { Alive: true } ship || ship.Banner != job.Banner ||
                ship.Cargo[job.Material] < job.Units)
            {
                job.Phase = P2RivalPhase.Failed;
                job.ClosedTick = State.Tick;
                job.Note = $"Carrier lost or captured before delivery; {job.Units} t {job.Material} lost with it.";
                if (Find(job.Carrier) is { Alive: true } lost && lost.Cargo[job.Material] >= job.Units)
                    lost.Cargo = lost.Cargo.Add(job.Material, -job.Units);
                EmitFact(SettlementFactKind.AgreementChanged, $"p2:rival:{job.Id}", $"p2:rival:{job.Id}:failed:{State.Tick}",
                    actor: job.Banner.ToString(), receiver: job.Destination.Value.ToString(), beneficiary: job.Banner,
                    quantity: job.Units, cost: job.Cost, ship: job.Carrier, origin: job.Supplier, destination: job.Destination,
                    material: job.Material, detail: "rival_relief=failed");
                continue;
            }
            if (job.Phase == P2RivalPhase.ToSupplier)
            {
                if (State.Tick < job.PickupTick) continue;
                job.Phase = P2RivalPhase.Loaded;
            }
            if (job.Phase == P2RivalPhase.Loaded)
            {
                if (State.Tick < job.DeliveryTick) continue;
                if (At(job.Destination).Port is not { } destination || !Accessible(job.Banner, job.Destination))
                {
                    job.Phase = P2RivalPhase.Failed;
                    job.ClosedTick = State.Tick;
                    job.Note = "Destination port lost before rival delivery.";
                    continue;
                }
                if (AvailableCapacity(job.Destination, false) < job.Units)
                {
                    if (State.Tick > job.DeliveryTick + 60L * TicksPerSecond)
                    {
                        job.Phase = P2RivalPhase.Failed;
                        job.ClosedTick = State.Tick;
                        job.Note = "Destination depot remained full; rival lot lost.";
                    }
                    continue;
                }
                ship.Cargo = ship.Cargo.Add(job.Material, -job.Units);
                destination.Stock = destination.Stock.Add(job.Material, job.Units);
                RecordStockFlow(destination, job.Material, StockPool.Depot, job.Units);
                job.Phase = P2RivalPhase.Done;
                job.ClosedTick = State.Tick;
                EmitFact(SettlementFactKind.FreightDelivered, $"p2:rival:{job.Id}",
                    $"p2:rival:{job.Id}:delivered:{State.Tick}", actor: job.Carrier.Value.ToString(),
                    receiver: job.Destination.Value.ToString(), beneficiary: job.Banner, quantity: job.Units,
                    cost: job.Cost, ship: job.Carrier, origin: job.Supplier, destination: job.Destination,
                    material: job.Material, detail: "rival_relief=delivered");
                if (obligation is not null && obligation.Status == P2ObligationStatus.Open &&
                    obligation.Beneficiary == job.Destination && obligation.Material == job.Material)
                {
                    obligation.RivalUnits = Math.Min(obligation.Units, obligation.RivalUnits + job.Units);
                    obligation.Solver = Catalog.Faction(job.Banner).Name;
                    obligation.ClosedTick = State.Tick;
                    obligation.Revision++;
                    if (obligation.UnitsFilled + obligation.UnitsReserved + obligation.RivalUnits >= obligation.Units)
                    {
                        obligation.Status = P2ObligationStatus.Solved;
                        obligation.ReleaseCause = P2ReleaseCause.SolvedByOther;
                    }
                }
            }
        }
    }

    // ---------- 2A settlement, expiry, damage, capture and save interruption ----------

    private void StepP2Obligations()
    {
        if (State.P2Obligations is not { Count: > 0 } list) return;
        // Settle from verified FreightDelivered facts first so an exact-deadline arrival pays before expiry runs.
        if (State.Facts is { Recent.Count: > 0 } facts)
        {
            var maxFactId = State.P2LastFactId;
            for (var fi = 0; fi < facts.Recent.Count; fi++)
            {
                var id = facts.Recent[fi].Id;
                if (id > maxFactId) maxFactId = id;
            }
            if (maxFactId > State.P2LastFactId)
            {
                foreach (var fact in facts.Recent.Where(f => f.Id > State.P2LastFactId).OrderBy(f => f.Id))
                {
                    if (fact.Kind == SettlementFactKind.FreightDelivered && fact.Destination is { } destination &&
                        fact.Material is { } material && fact.Quantity > 0)
                        P2SettleObligationFact(fact, destination, material, fact.Quantity);
                }
                State.P2LastFactId = maxFactId;
            }
        }
        foreach (var item in list)
        {
            if (item.Status is not (P2ObligationStatus.Open or P2ObligationStatus.Accepted or P2ObligationStatus.Guaranteed)) continue;
            // Capture or access loss: releasing once is enough, even when a save is interrupted between detection and release.
            if (At(item.Beneficiary).Port is null || At(item.Beneficiary).Port!.Owner != item.Sponsor ||
                !Accessible(item.Sponsor, item.Beneficiary))
            {
                P2CloseObligation(item, P2ObligationStatus.Released, P2ReleaseCause.Capture,
                    $"Capture or access loss at {Spec(item.Beneficiary).Name}");
                continue;
            }
            if (item.Status == P2ObligationStatus.Open && CurrentRelayCellNeed(item.Beneficiary) <= P2ClearThreshold)
            {
                // Open obligations close for free when the world recovers; renewals wait out the quiet period.
                item.Status = P2ObligationStatus.Solved;
                item.ReleaseCause = P2ReleaseCause.SolvedByOther;
                item.Solver = "Recovered";
                item.ClosedTick = State.Tick;
                item.Revision++;
                continue;
            }
            if (State.Tick > item.DeadlineTick)
                P2CloseObligation(item, P2ObligationStatus.Expired, P2ReleaseCause.Expired,
                    $"Deadline at {item.DeadlineTick / TicksPerSecond}s passed");
        }
    }

    private void P2SettleObligationFact(SettlementFact fact, SectorId destination, Material material, int quantity)
    {
        if (State.P2Obligations is not { Count: > 0 } list) return;
        var remaining = quantity;
        foreach (var item in list)
        {
            if (remaining <= 0) break;
            if (item.Status is not (P2ObligationStatus.Accepted or P2ObligationStatus.Guaranteed)) continue;
            if (item.Beneficiary != destination || item.Material != material || item.UnitsReserved <= 0) continue;
            if (fact.Tick > item.DeadlineTick) continue; // late arrival after deadline never pays
            var take = Math.Min(remaining, item.UnitsReserved);
            if (take <= 0) continue;
            remaining -= take;
            var pay = Math.Min(item.HeldCredits, take * item.RewardPerUnit);
            item.UnitsReserved -= take;
            item.UnitsFilled += take;
            item.HeldCredits -= pay;
            Of(fact.Beneficiary).Credits = checked(Of(fact.Beneficiary).Credits + pay);
            RecordEconomy(EconomyEntryKind.Services, destination, fact.Beneficiary, EconomyAccount.Escrow,
                EconomyAccount.Faction, pay);
            item.Revision++;
            EmitFact(SettlementFactKind.AgreementChanged, $"p2:obl:{item.Id}",
                $"p2:obl:{item.Id}:filled:{fact.Id}:{item.Revision}",
                actor: fact.Beneficiary.ToString(), receiver: destination.Value.ToString(), beneficiary: fact.Beneficiary,
                quantity: take, cost: pay, ship: fact.Ship, origin: fact.Origin, destination: destination,
                material: material, detail: $"obligation=filled;fact={fact.Id};exact_deadline={fact.Tick == item.DeadlineTick}");
            if (item.UnitsFilled + item.RivalUnits >= item.Units)
            {
                item.Status = P2ObligationStatus.Filled;
                item.ReleaseCause = P2ReleaseCause.Filled;
                item.Solver = fact.Beneficiary.ToString();
                item.ClosedTick = State.Tick;
                P2ReleaseObligationHold(item, "Filled");
            }
        }
    }

    private void P2CloseObligation(P2ReliefObligation item, P2ObligationStatus status, P2ReleaseCause cause, string note)
    {
        if (item.Status is not (P2ObligationStatus.Open or P2ObligationStatus.Accepted or P2ObligationStatus.Guaranteed)) return;
        P2ReleaseObligationHold(item, note);
        item.Status = status;
        item.ReleaseCause = cause;
        item.ClosedTick = State.Tick;
        item.ReleaseNote = note;
        item.Revision++;
        EmitFact(SettlementFactKind.AgreementChanged, $"p2:obl:{item.Id}",
            $"p2:obl:{item.Id}:{cause}:{State.Tick}",
            actor: item.Payer.ToString(), receiver: item.Beneficiary.Value.ToString(), beneficiary: item.Payer,
            quantity: item.UnitsReserved, cost: item.HeldCredits, detail: $"obligation={cause};note={note.Length}");
    }

    public ActionResult P2ReportDamagedStock(SectorId sector, Material material, int units)
    {
        if (!Valid(sector) || !Enum.IsDefined(material) || units <= 0)
            return ActionResult.Reject("Choose a valid sector, material and positive damaged tonnage.");
        if (At(sector).Port is not { } port) return ActionResult.Reject("No port stock exists to damage there.");
        var damaged = Math.Min(units, port.Stock[material]);
        if (damaged <= 0) return ActionResult.Reject("No depot stock of that material was damaged.");
        port.Stock = port.Stock.Add(material, -damaged);
        RecordStockFlow(port, material, StockPool.Depot, -damaged);
        var released = 0;
        foreach (var item in State.P2Obligations ?? [])
        {
            if (item.Beneficiary != sector || item.Material != material) continue;
            if (item.Status is not (P2ObligationStatus.Open or P2ObligationStatus.Accepted or P2ObligationStatus.Guaranteed)) continue;
            P2CloseObligation(item, P2ObligationStatus.Released, P2ReleaseCause.DamagedStock,
                $"{damaged} t {material} damaged in depot; holds released once");
            released++;
        }
        return ActionResult.Accept($"Damaged {damaged} t {material} at {Spec(sector).Name}; " +
            $"{released} obligation(s) released and holds returned once.");
    }

}

// ---------- 2B: eight template opportunities from actual world incidents ----------

public enum P2TemplateKind
{
    RelayShortage, RivalReplacement, LaneProtection, ProspectingConcession,
    WarMediation, RefineryReconstruction, RouteDevelopment, SettlementRescue
}

public enum P2TemplateStatus { Unmet, Active, Solved, Obsolete, Unfunded, Impossible, Declined }

public sealed class P2EdgeOpportunity
    {
        public int Id { get; set; }
        public int Episode { get; set; }
        public P2TemplateKind Template { get; set; }
        public string CauseKey { get; set; } = "";
        public SectorId Sector { get; set; }
        public SectorId OtherSector { get; set; }
        public Banner Sponsor { get; set; }
        public Banner Payer { get; set; }
        public string PayerAccount { get; set; } = "Freehold treasury";
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public Banner? Counterparty { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public Banner? OtherBanner { get; set; }
        public Branch? PrivilegeBranch { get; set; }
        public string Objective { get; set; } = "";
        public string Evidence { get; set; } = "";
        public string CompletionTest { get; set; } = "";
        public string Consequences { get; set; } = "";
        public string Recommendation { get; set; } = "";
        public int FundingRequired { get; set; }
        public int Reward { get; set; }
        public int HeldCredits { get; set; }
        public int Revision { get; set; }
        public int Baseline { get; set; }
        public long CreatedTick { get; set; }
        public long AcceptedTick { get; set; }
        public long AvailabilityTick { get; set; }
        public long DeadlineTick { get; set; }
        public long ClosedTick { get; set; }
        public long DeclinedTick { get; set; }
        public P2TemplateStatus Status { get; set; }
        public bool MissedObligation { get; set; }
        public int Urgency { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? EligibilityBlocker { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Solver { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? RefusalReasons { get; set; }
    }

    public sealed class P2BranchQualification
    {
        public Branch Branch { get; set; }
        public BranchPrivilegeStatus Status { get; set; }
        public int TemplateId { get; set; }
        public long GrantedTick { get; set; }
        public long ExpiresTick { get; set; }
        public long SuspendedTick { get; set; }
        public long CureUntilTick { get; set; }
        public int PremiumPercent { get; set; }
        public bool PremiumDeclined { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Evidence { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Responsibility { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Blocker { get; set; }
    }

    public readonly record struct P2TemplateQuote(int Id, P2TemplateKind Template, P2TemplateStatus Status,
        bool Eligible, int Reward, int FundingRequired, long DeadlineTick, int Revision, string Reasons,
        string? Blocker, string Recommendation);

    public readonly record struct P2QualificationOffer(Branch Branch, string Name, string Privilege, string Evidence,
        int Standing, bool Eligible, bool Active, string? Blocker, string Responsibility, string EligibilityReasons,
        string RefusalReasons, int PremiumPercent, bool PremiumDeclined);

    public readonly record struct P2PremiumOffer(Branch Branch, int TemplateId, string Name, int PremiumPercent,
        bool Eligible, bool Active, bool Declined, string Evidence, string? Blocker, string Responsibility);

    public sealed partial class CampaignState
    {
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public List<P2EdgeOpportunity>? P2Templates { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public List<P2BranchQualification>? P2Qualifications { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public long P2LastTemplateScanTick { get; set; }
    }

public sealed partial class Campaign
{
    public IReadOnlyList<P2EdgeOpportunity> P2Templates => State.P2Templates ?? (IReadOnlyList<P2EdgeOpportunity>)[];

    public IReadOnlyList<P2EdgeOpportunity> P2OpenTemplates() =>
        P2Templates.Where(t => t.Status is P2TemplateStatus.Unmet or P2TemplateStatus.Active &&
            (t.EligibilityBlocker is null || t.Status == P2TemplateStatus.Active))
            .OrderByDescending(t => t.Urgency).ThenBy(t => t.CreatedTick).ThenBy(t => t.Id).ToList();

    public P2EdgeOpportunity? P2FindTemplate(int id) => State.P2Templates?.Find(t => t.Id == id);

    private static int P2DepositValue(Sector sector)
    {
        var value = sector.Rocks.Sum(r => Math.Max(0, r.Units) * Math.Max(1, r.Grade));
        if (sector.Deposit is { } tap) value += Math.Max(0, tap.Stored + tap.Remaining);
        return value;
    }

    private P2EdgeOpportunity? P2CreateTemplate(P2TemplateKind kind, SectorId sector, SectorId other, Banner sponsor,
        Banner payer, Banner? counterparty, Banner? otherBanner, Branch? privilege, string key, string evidence,
        string objective, string completion, string consequences, string recommendation, int funding, int reward,
        int urgency, int baseline = 0)
    {
        var list = State.P2Templates;
        if (list is null) return null;
        if (list.Any(t => t.Template == kind)) return null;
        if (list.Count >= 32) return null;
        var episodes = State.P2Episodes ??= [];
        var episode = episodes.GetValueOrDefault(key) + 1;
        episodes[key] = episode;
        var item = new P2EdgeOpportunity
        {
            Id = P2NextId(), Episode = episode, Template = kind, CauseKey = key, Sector = sector,
            OtherSector = other, Sponsor = sponsor, Payer = payer, PayerAccount = $"{payer} treasury",
            Counterparty = counterparty, OtherBanner = otherBanner, PrivilegeBranch = privilege,
            Objective = objective, Evidence = evidence, CompletionTest = completion, Consequences = consequences,
            Recommendation = recommendation, FundingRequired = funding, Reward = reward, Baseline = baseline,
            Revision = 1, CreatedTick = State.Tick, AvailabilityTick = State.Tick,
            DeadlineTick = State.Tick + 240L * TicksPerSecond, Urgency = urgency, Status = P2TemplateStatus.Unmet
        };
        list.Add(item);
        EmitFact(SettlementFactKind.AccessChanged, $"p2:tpl:{item.Id}", $"p2:tpl:{item.Id}:open:{State.Tick}",
            actor: sponsor.ToString(), receiver: sector.Value.ToString(), beneficiary: payer,
            quantity: 1, cost: funding, detail: $"template={kind};episode={episode}");
        return item;
    }

    private bool HasP2Template(P2TemplateKind kind)
    {
        var list = State.P2Templates;
        if (list is null) return false;
        for (var i = 0; i < list.Count; i++)
            if (list[i].Template == kind) return true;
        return false;
    }

    public void P2RefreshTemplates()
    {
        State.P2Templates ??= [];
        if (!HasP2Template(P2TemplateKind.RelayShortage))
        {
            Sector? sector = null;
            var bestNeed = -1;
            foreach (var candidate in State.Sectors)
            {
                if (candidate.Port is null) continue;
                var needNow = CurrentRelayCellNeed(candidate.Id);
                if (needNow < P2OpenThreshold) continue;
                if (needNow < bestNeed || needNow == bestNeed && sector is not null && candidate.Id.Value >= sector.Id.Value) continue;
                bestNeed = needNow;
                sector = candidate;
            }
            if (sector is not null)
            {
                var needNow = CurrentRelayCellNeed(sector.Id);
                P2CreateTemplate(P2TemplateKind.RelayShortage, sector.Id, default, Banner.Freehold, Banner.Freehold,
                    null, null, Branch.Transit, $"relay-cells:{sector.Id.Value}",
                    "SupplyForecast relay stocks below reserve", $"Supply {Math.Min(12, needNow)} t Cells to {Spec(sector.Id).Name}",
                    "Verified delivery restores relay supply", "Sponsor pays reward on verified receipt", "Deliver cells through the normal dispatcher", 80, 180, needNow * 10);
            }
        }
        if (!HasP2Template(P2TemplateKind.RivalReplacement))
        {
            foreach (var banner in new[] { Banner.Meridian, Banner.Cinder, Banner.Vesper })
            {
                if (Of(banner).Losses < 1) continue;
                var baseline = State.Ships.Count(s => s.Alive && s.Banner == banner);
                var target = State.Sectors.FirstOrDefault(s => s.Port is { Owner: var o } yardPort && o == banner && yardPort.Has(Facility.Shipyard))?.Id ?? Catalog.Home;
                if (P2CreateTemplate(P2TemplateKind.RivalReplacement, target, default, banner, banner, banner, null,
                    Branch.Industry, $"rival-loss:{banner}:{Of(banner).Losses}",
                    $"{Catalog.Faction(banner).Name} lost {Of(banner).Losses} hull(s)", $"Replace a {Catalog.Faction(banner).Name} hull at {Spec(target).Name}",
                    "A replacement hull launches for that house", "Signed commitment is preserved; the payer funds the replacement", "Queue a hull at the house yard", 100, 160, 90, baseline) is { } created)
                    break;
            }
        }
        if (!HasP2Template(P2TemplateKind.LaneProtection))
        {
            var observations = State.RouteObservations;
            var bestLosses = 1;
            var laneSource = default(SectorId);
            var laneDestination = default(SectorId);
            if (observations is { Count: > 1 })
            {
                for (var oi = 0; oi < observations.Count; oi++)
                {
                    var sample = observations[oi];
                    if (sample.Outcome != "loss") continue;
                    var losses = 0;
                    for (var oj = 0; oj < observations.Count; oj++)
                    {
                        var other = observations[oj];
                        if (other.Outcome == "loss" && other.Source == sample.Source && other.Destination == sample.Destination)
                            losses++;
                    }
                    if (losses < 2 || losses < bestLosses) continue;
                    if (losses == bestLosses && (sample.Source.Value > laneSource.Value ||
                        sample.Source == laneSource && sample.Destination.Value >= laneDestination.Value)) continue;
                    bestLosses = losses;
                    laneSource = sample.Source;
                    laneDestination = sample.Destination;
                }
            }
            var lane = (Source: laneSource, Destination: laneDestination, Losses: bestLosses);
            if (lane.Source != default || lane.Destination != default)
                P2CreateTemplate(P2TemplateKind.LaneProtection, lane.Destination, lane.Source, Banner.Freehold, Banner.Freehold,
                    null, null, Branch.Security, $"lane-loss:{lane.Source}:{lane.Destination}",
                    $"{lane.Losses} observed losses on {Spec(lane.Source).Name}->{Spec(lane.Destination).Name}",
                    $"Provide escort protection on {Spec(lane.Source).Name}->{Spec(lane.Destination).Name}",
                    "Fulfilled protection posting covers the lane", "Bounty paid only to an escort that covers the lane", "Fund and fulfil a protection posting", 60, 150, lane.Losses * 20);
        }
        if (!HasP2Template(P2TemplateKind.ProspectingConcession))
        {
            Sector? sector = null;
            var bestDeposit = 20;
            for (var si = 0; si < State.Sectors.Count; si++)
            {
                var candidate = State.Sectors[si];
                if (candidate.Rocks.Count == 0 && candidate.Deposit is null) continue;
                var value = P2DepositValue(candidate);
                if (value <= bestDeposit) continue;
                bestDeposit = value;
                sector = candidate;
            }
            if (sector is not null)
                P2CreateTemplate(P2TemplateKind.ProspectingConcession, sector.Id, default, Banner.Freehold, Banner.Freehold,
                    null, null, Branch.Prospect, $"deposit:{sector.Id.Value}",
                    $"High-value deposit of {P2DepositValue(sector)} grade-tons at {Spec(sector.Id).Name}",
                    $"Survey the deposit at {Spec(sector.Id).Name}", "Survey bit set for the sector; sale or exclusivity changes rights",
                    "Sale of the lead changes who may exploit it", "Survey the sector and sell under site rights", 60, 140, P2DepositValue(sector));
        }
        if (!HasP2Template(P2TemplateKind.WarMediation))
        {
            var pair = (A: default(Banner), B: default(Banner));
            foreach (var a in Catalog.Banners)
            foreach (var b in Catalog.Banners)
            {
                if (a >= b || a == Banner.Freehold || b == Banner.Freehold) continue;
                if (Between(a, b) != Relation.War) continue;
                pair = (a, b);
                break;
            }
            if (pair.A != pair.B)
                P2CreateTemplate(P2TemplateKind.WarMediation, Catalog.Home, default, Banner.Freehold, Banner.Freehold,
                    pair.A, pair.B, Branch.Diplomacy, $"war:{pair.A}:{pair.B}",
                    $"Credible war warning between {Catalog.Faction(pair.A).Name} and {Catalog.Faction(pair.B).Name}",
                    $"Mediate an end to the {Catalog.Faction(pair.A).Name}-{Catalog.Faction(pair.B).Name} war",
                    "The warring houses return to a non-war relation", "Terms and conflicting agreements must be disclosed",
                    "Offer mediation and witness a de-escalation", 100, 190, 200);
        }
        if (!HasP2Template(P2TemplateKind.RefineryReconstruction))
        {
            Sector? sector = null;
            foreach (var candidate in State.Sectors)
            {
                if (candidate.Port is not { Owner: Banner.Freehold } candidatePort || !candidatePort.Has(Facility.Refinery) ||
                    candidatePort.Integrity * 100 >= candidatePort.MaximumIntegrity * 50) continue;
                if (sector is null || candidate.Id.Value < sector.Id.Value) sector = candidate;
            }
            if (sector is not null)
                P2CreateTemplate(P2TemplateKind.RefineryReconstruction, sector.Id, default, Banner.Freehold, Banner.Freehold,
                    null, null, Branch.Industry, $"refinery:{sector.Id.Value}",
                    $"Refinery at {Spec(sector.Id).Name} disabled at {sector.Port!.Integrity}/{sector.Port.MaximumIntegrity} integrity",
                    $"Restore the refinery at {Spec(sector.Id).Name}", "Refinery integrity restored above 80% of maximum",
                    "Reserve materials and meet the completion deadline", "Reserve repair inputs and defend the yard", 70, 170, 120);
        }
        if (!HasP2Template(P2TemplateKind.RouteDevelopment))
        {
            Sector? sector = null;
            foreach (var candidate in State.Sectors)
            {
                if (candidate.Id == Catalog.Home || candidate.Port is null || !Charted(candidate.Id) ||
                    (RouteRecordOf(Catalog.Home, candidate.Id)?.Deliveries ?? 0) != 0 ||
                    !FindLane(Catalog.Home, candidate.Id, Banner.Freehold, false, out _, out _)) continue;
                if (sector is null || candidate.Id.Value < sector.Id.Value) sector = candidate;
            }
            if (sector is not null)
                P2CreateTemplate(P2TemplateKind.RouteDevelopment, sector.Id, Catalog.Home, Banner.Freehold, Banner.Freehold,
                    null, null, Branch.Transit, $"route:{sector.Id.Value}",
                    $"Newly viable lane {Spec(Catalog.Home).Name}->{Spec(sector.Id).Name} has no completed delivery",
                    $"Develop commercial traffic on {Spec(Catalog.Home).Name}->{Spec(sector.Id).Name}",
                    "A verified delivery is recorded on the route", "A delayed route may need an alternate carrier",
                    "Book and complete a freight delivery on the lane", 60, 150, 70);
        }
        if (!HasP2Template(P2TemplateKind.SettlementRescue))
        {
            SettlementRecord? record = null;
            if (State.Settlements is { } settlements)
                foreach (var candidateRecord in settlements)
                    if (candidateRecord.Population > 0 && (record is null || candidateRecord.Sector.Value < record.Sector.Value))
                        record = candidateRecord;
            if (record is not null)
            {
                var sector = At(record.Sector);
                var distressed = sector.Port is not { Owner: Banner.Freehold } || !Supplied(record.Sector) ||
                    sector.Port.Integrity * 100 < sector.Port.MaximumIntegrity * 30;
                if (distressed)
                {
                    var exchange = State.Sectors.Where(s => s.Port is { Owner: Banner.Freehold } p && p.Has(Facility.Exchange) &&
                        FindLane(Catalog.Home, s.Id, Banner.Freehold, false, out _, out _)).Select(s => s.Id).OrderBy(id => id.Value).FirstOrDefault();
                    P2CreateTemplate(P2TemplateKind.SettlementRescue, record.Sector, exchange, Banner.Freehold, Banner.Freehold,
                        null, null, Branch.Transit, $"rescue:{record.Sector.Value}",
                        $"{record.Population} civilians isolated at {Spec(record.Sector).Name}",
                        $"Rescue the isolated settlement at {Spec(record.Sector).Name}",
                        "Settlement supplied again with a Freehold port", "Requires actual transport and destination",
                        "Dispatch relief through the normal dispatcher", 80, 180, 160);
                }
            }
        }
        foreach (var t in State.P2Templates)
        {
            if (t.Status is P2TemplateStatus.Solved or P2TemplateStatus.Obsolete or P2TemplateStatus.Declined) continue;
            if (t.Status == P2TemplateStatus.Active)
            {
                // Completion is settled explicitly through P2SettleTemplate after the verified action,
                // so an active obligation never pays on its own scan.
                if (!P2TemplateExists(t))
                {
                    P2ReleaseTemplateHold(t, "Condition vanished while active");
                    t.Status = P2TemplateStatus.Obsolete;
                    t.MissedObligation = true;
                    t.ClosedTick = State.Tick;
                    t.EligibilityBlocker = "The incident became obsolete before completion.";
                    t.Revision++;
                    continue;
                }
                if (State.Tick > t.DeadlineTick)
                {
                    P2ReleaseTemplateHold(t, "Deadline missed");
                    t.Status = P2TemplateStatus.Obsolete;
                    t.MissedObligation = true;
                    t.ClosedTick = State.Tick;
                    t.EligibilityBlocker = "Completion deadline missed; obligation closed in order.";
                    t.Revision++;
                }
                continue;
            }
            if (!P2TemplateExists(t))
            {
                var completed = P2TemplateCompleted(t);
                t.Status = completed ? P2TemplateStatus.Solved : P2TemplateStatus.Obsolete;
                t.ClosedTick = State.Tick;
                t.EligibilityBlocker = completed ? null : "The incident is no longer present.";
                t.Revision++;
                continue;
            }
            var blocker = P2TemplateImpossibleBlocker(t);
            if (blocker is not null)
            {
                t.Status = P2TemplateStatus.Impossible;
                t.EligibilityBlocker = blocker;
                t.RefusalReasons = $"Impossible: {blocker}";
            }
            else if (Of(t.Payer).Credits < t.FundingRequired && t.Status != P2TemplateStatus.Active)
            {
                t.Status = P2TemplateStatus.Unfunded;
                t.EligibilityBlocker = $"Payer {Catalog.Faction(t.Payer).Name} needs {t.FundingRequired:N0} cr to fund this response.";
                t.RefusalReasons = $"Unfunded: {t.EligibilityBlocker}";
            }
            else
            {
                t.Status = P2TemplateStatus.Unmet;
                t.EligibilityBlocker = null;
                t.RefusalReasons = null;
            }
        }
    }

    private void P2ReleaseTemplateHold(P2EdgeOpportunity t, string note)
    {
        if (t.HeldCredits <= 0) return;
        var refund = t.HeldCredits;
        t.HeldCredits = 0;
        Of(t.Payer).Credits = checked(Of(t.Payer).Credits + refund);
        RecordEconomy(EconomyEntryKind.FreightRelease, t.Sector, t.Payer, EconomyAccount.Escrow,
            EconomyAccount.Faction, refund);
        t.Consequences = $"{note}; released {refund} cr to {t.Payer} at tick {State.Tick}";
    }

    private bool P2TemplateCompleted(P2EdgeOpportunity t) => t.Template switch
    {
        P2TemplateKind.RelayShortage => At(t.Sector).Port is { Owner: Banner.Freehold } relayPort && relayPort.Has(Facility.Relay) &&
            CurrentRelayCellNeed(t.Sector) <= P2ClearThreshold,
        P2TemplateKind.RivalReplacement => t.Counterparty is { } banner && State.Ships.Count(s => s.Alive && s.Banner == banner) > t.Baseline,
        P2TemplateKind.LaneProtection => (State.EscortRequests?.Any(r => r.Source == t.OtherSector && r.Destination == t.Sector && r.Fulfilled) ?? false) ||
            (State.P2ProtectionPostings?.Any(p => p.Source == t.OtherSector && p.Destination == t.Sector && p.Fulfilled) ?? false),
        P2TemplateKind.ProspectingConcession => State.Progress.SurveyMask.Contains(t.Sector.Value),
        P2TemplateKind.WarMediation => t.Counterparty is { } a && t.OtherBanner is { } b && Between(a, b) != Relation.War &&
            State.Treaties?.Any(tr => tr.Active && !tr.Breached && (tr.Counterparty == a || tr.Counterparty == b)) == true,
        P2TemplateKind.RefineryReconstruction => At(t.Sector).Port is { Owner: Banner.Freehold } reel &&
            reel.Has(Facility.Refinery) && reel.Integrity * 100 >= reel.MaximumIntegrity * 80,
        P2TemplateKind.RouteDevelopment => (RouteRecordOf(t.OtherSector, t.Sector)?.Deliveries ?? 0) >= 1,
        P2TemplateKind.SettlementRescue => State.Settlements?.Find(s => s.Sector == t.Sector) is { Population: > 0 } &&
            At(t.Sector).Port is { Owner: Banner.Freehold } && Supplied(t.Sector),
        _ => false
    };

    private int CountLaneLosses(SectorId source, SectorId destination)
    {
        if (State.RouteObservations is not { Count: > 0 } observations) return 0;
        var count = 0;
        for (var i = 0; i < observations.Count; i++)
        {
            var o = observations[i];
            if (o.Outcome == "loss" && o.Source == source && o.Destination == destination && ++count >= 2) return count;
        }
        return count;
    }

    private bool P2TemplateExists(P2EdgeOpportunity t) => t.Template switch
    {
        P2TemplateKind.RelayShortage => At(t.Sector).Port is { Owner: Banner.Freehold } relay && relay.Has(Facility.Relay) &&
            CurrentRelayCellNeed(t.Sector) >= P2OpenThreshold,
        P2TemplateKind.RivalReplacement => t.Counterparty is { } banner && Of(banner).Losses >= 1,
        P2TemplateKind.LaneProtection => CountLaneLosses(t.OtherSector, t.Sector) >= 2,
        P2TemplateKind.ProspectingConcession => P2DepositValue(At(t.Sector)) >= 20,
        P2TemplateKind.WarMediation => t.Counterparty is { } a && t.OtherBanner is { } b && Between(a, b) == Relation.War,
        P2TemplateKind.RefineryReconstruction => At(t.Sector).Port is { Owner: Banner.Freehold } reel2 &&
            reel2.Has(Facility.Refinery) && reel2.Integrity * 100 < reel2.MaximumIntegrity * 50,
        P2TemplateKind.RouteDevelopment => At(t.Sector).Port is { } && Charted(t.Sector),
        P2TemplateKind.SettlementRescue => State.Settlements?.Find(s => s.Sector == t.Sector) is { Population: > 0 } &&
            (At(t.Sector).Port is not { } settlePort || settlePort.Owner != Banner.Freehold || !Supplied(t.Sector) ||
             settlePort.Integrity * 100 < settlePort.MaximumIntegrity * 30),
        _ => false
    };

    private string? P2TemplateImpossibleBlocker(P2EdgeOpportunity t)
    {
        switch (t.Template)
        {
            case P2TemplateKind.RelayShortage:
                for (var i = 0; i < State.Sectors.Count; i++)
                {
                    var s = State.Sectors[i];
                    if (s.Id == t.Sector || s.Port is not { } p) continue;
                    var stock = p.Owner == Banner.Freehold ? p.Stock.Cells : p.MarketStock.Cells;
                    if (stock < Math.Min(2, t.FundingRequired > 0 ? 2 : 2) || stock < 1) continue;
                    if (FindLane(s.Id, t.Sector, Banner.Freehold, false, out _, out _)) return null;
                }
                return "No usable cell supplier or route can reach the relay.";
            case P2TemplateKind.RivalReplacement:
                return t.Counterparty is { } rb && State.Sectors.Any(s => s.Port is { Owner: var o } yard && yard.Has(Facility.Shipyard) && o == rb)
                    ? null : "No rival shipyard can accept the replacement order.";
            case P2TemplateKind.LaneProtection:
                return At(t.OtherSector).Port is { Owner: Banner.Freehold } sp && FindLane(t.OtherSector, t.Sector, Banner.Freehold, false, out _, out _)
                    ? null : "No reachable Freehold port can fund and cover this lane.";
            case P2TemplateKind.ProspectingConcession:
                if (At(t.Sector).Port is { Owner: var po } && po != Banner.Freehold && Between(Banner.Freehold, po) == Relation.War)
                    return "Sector jurisdiction is hostile; no survey licence is available.";
                return null;
            case P2TemplateKind.WarMediation:
                if (t.Counterparty is { } a && t.OtherBanner is { } b &&
                    (Between(Banner.Freehold, a) == Relation.War || Between(Banner.Freehold, b) == Relation.War))
                    return "Mediator cannot reach both warring houses.";
                return null;
            case P2TemplateKind.RefineryReconstruction:
                return Supplied(t.Sector) ? null : "Port is unsupplied; reconstruction cannot start.";
            case P2TemplateKind.RouteDevelopment:
                if (!Charted(t.Sector)) return "Sector is uncharted; no commercial route exists.";
                if (At(t.Sector).Port is { Owner: var owner } && Between(Banner.Freehold, owner) == Relation.War)
                    return "Destination port is hostile; commercial development is blocked.";
                return null;
            case P2TemplateKind.SettlementRescue:
                return State.Ships.Any(s => s.Alive && s.Banner == Banner.Freehold && s.Id != State.Flagship &&
                    s.Crew >= s.RequiredCrew && s.Capacity >= 2 && s.Freight is null && s.Shipment is null)
                    ? null : "No capable transport is available to rescue the settlement.";
            default:
                return "Response action is unavailable.";
        }
    }

    public P2TemplateQuote P2QuoteTemplate(int id)
    {
        if (P2FindTemplate(id) is not { } t)
            return new(id, default, P2TemplateStatus.Obsolete, false, 0, 0, 0, 0, "", "Select an opportunity.", "");
        P2RefreshTemplates();
        var eligible = false;
        string? blocker = null;
        var reasons = new List<string>();
        switch (t.Status)
        {
            case P2TemplateStatus.Unmet:
                eligible = true;
                reasons.Add($"Eligible: {t.Evidence}");
                break;
            case P2TemplateStatus.Active:
                blocker = "The opportunity is already active.";
                reasons.Add("Refused: active obligation must be completed or exited.");
                break;
            case P2TemplateStatus.Solved:
                blocker = "The opportunity is already solved.";
                break;
            case P2TemplateStatus.Obsolete:
                blocker = "The opportunity is obsolete; the incident no longer exists.";
                break;
            case P2TemplateStatus.Unfunded:
                blocker = t.EligibilityBlocker ?? "Sponsor cannot fund the response.";
                break;
            case P2TemplateStatus.Impossible:
                blocker = t.EligibilityBlocker ?? "No feasible response exists.";
                break;
            case P2TemplateStatus.Declined:
                blocker = "The offer was declined; earned rewards remain intact.";
                break;
        }
        if (Between(Banner.Freehold, t.Payer) == Relation.War)
        {
            reasons.Add($"Refused: war with payer {Catalog.Faction(t.Payer).Name}.");
            if (blocker is null) { eligible = false; blocker = "Payer relations are at war."; }
        }
        return new(t.Id, t.Template, t.Status, eligible, t.Reward, t.FundingRequired, t.DeadlineTick, t.Revision,
            string.Join("; ", reasons), blocker, t.Recommendation);
    }

    public ActionResult P2AcceptTemplate(int id, int revision)
    {
        if (P2FindTemplate(id) is not { } t) return ActionResult.Reject("Select an active opportunity offer.");
        P2RefreshTemplates();
        if (t.Revision != revision) return ActionResult.Reject("The opportunity terms changed. Review the revised offer.");
        var quote = P2QuoteTemplate(id);
        if (quote.Blocker is { } blocker) return ActionResult.Reject(blocker);
        if (!quote.Eligible) return ActionResult.Reject("Opportunity is not eligible.");
        if (Of(t.Payer).Credits < t.FundingRequired)
            return ActionResult.Reject($"Payer {Catalog.Faction(t.Payer).Name} needs {t.FundingRequired:N0} cr.");
        Of(t.Payer).Credits = checked(Of(t.Payer).Credits - t.FundingRequired);
        t.HeldCredits = t.FundingRequired;
        t.AcceptedTick = State.Tick;
        t.Status = P2TemplateStatus.Active;
        t.Revision++;
        RecordEconomy(EconomyEntryKind.FreightReservation, t.Sector, t.Payer, EconomyAccount.Faction,
            EconomyAccount.Escrow, t.FundingRequired);
        EmitFact(SettlementFactKind.AgreementChanged, $"p2:tpl:{t.Id}", $"p2:tpl:{t.Id}:accept:{State.Tick}:{t.Revision}",
            actor: t.Payer.ToString(), receiver: t.Sector.Value.ToString(), beneficiary: t.Payer,
            quantity: 1, cost: t.FundingRequired, detail: $"template={t.Template};privilege={t.PrivilegeBranch}");
        if (t.PrivilegeBranch is { } branch) P2GrantQualificationForTemplate(t, branch);
        return ActionResult.Accept($"Accepted {t.Template} opportunity {t.Id}: {t.Objective}. " +
            $"{t.FundingRequired:N0} cr held; completion test: {t.CompletionTest}. Consequences: {t.Consequences}.");
    }

    public ActionResult P2DeclineTemplate(int id)
    {
        if (P2FindTemplate(id) is not { } t) return ActionResult.Reject("Select an opportunity offer.");
        if (t.Status is P2TemplateStatus.Active)
            return ActionResult.Reject("An active opportunity must be exited in order rather than declined.");
        if (t.Status is P2TemplateStatus.Solved or P2TemplateStatus.Obsolete)
            return ActionResult.Reject("That opportunity is already closed.");
        t.Status = P2TemplateStatus.Declined;
        t.DeclinedTick = State.Tick;
        t.ClosedTick = State.Tick;
        t.EligibilityBlocker = "Declined; earned rewards, company record and branch qualifications remain intact.";
        t.Revision++;
        EmitFact(SettlementFactKind.AgreementChanged, $"p2:tpl:{t.Id}", $"p2:tpl:{t.Id}:declined:{State.Tick}",
            actor: Banner.Freehold.ToString(), receiver: t.Sector.Value.ToString(), beneficiary: Banner.Freehold,
            detail: $"template={t.Template};rewards_preserved=true");
        return ActionResult.Accept($"Declined {t.Template} opportunity {t.Id}; earned rewards and company record remain intact.");
    }

    public ActionResult P2SettleTemplate(int id, string solver = "Freehold")
    {
        if (P2FindTemplate(id) is not { } t) return ActionResult.Reject("Select an active opportunity.");
        if (t.Status != P2TemplateStatus.Active) return ActionResult.Reject("Only an active opportunity can settle.");
        if (!P2TemplateCompleted(t))
            return ActionResult.Reject($"Completion test not met: {t.CompletionTest}.");
        var pay = Math.Min(t.HeldCredits, t.Reward);
        var refund = t.HeldCredits - pay;
        t.HeldCredits = 0;
        if (refund > 0) Of(t.Payer).Credits = checked(Of(t.Payer).Credits + refund);
        Of(Banner.Freehold).Credits = checked(Of(Banner.Freehold).Credits + pay);
        RecordEconomy(EconomyEntryKind.Services, t.Sector, Banner.Freehold, EconomyAccount.Escrow,
            EconomyAccount.Faction, pay);
        t.Status = P2TemplateStatus.Solved;
        t.Solver = solver;
        t.ClosedTick = State.Tick;
        t.Revision++;
        EmitFact(SettlementFactKind.AgreementChanged, $"p2:tpl:{t.Id}", $"p2:tpl:{t.Id}:solved:{State.Tick}",
            actor: solver, receiver: t.Sector.Value.ToString(), beneficiary: Banner.Freehold,
            quantity: 1, cost: pay, detail: $"template={t.Template};refund={refund}");
        return ActionResult.Accept($"Solved {t.Template} opportunity {t.Id}: reward {pay:N0} cr paid once" +
            (refund > 0 ? $", {refund:N0} cr unused funding returned." : "."));
    }

    public ActionResult P2RivalResolveTemplate(int id)
    {
        if (P2FindTemplate(id) is not { } t) return ActionResult.Reject("Select an opportunity.");
        if (t.Status is P2TemplateStatus.Solved or P2TemplateStatus.Obsolete)
            return ActionResult.Reject("That opportunity is already closed.");
        if (!P2TemplateExists(t)) return ActionResult.Reject("The incident no longer exists for a rival to resolve.");
        if (t.Template == P2TemplateKind.RelayShortage)
        {
            // Rival relief physically fills the relay shortfall at the beneficiary depot.
            var need = CurrentRelayCellNeed(t.Sector);
            if (need > 0 && At(t.Sector).Port is { } port)
            {
                var units = Math.Min(12, need);
                if (AvailableCapacity(t.Sector, false) >= units)
                {
                    port.Stock = port.Stock.Add(Material.Cells, units);
                    RecordStockFlow(port, Material.Cells, StockPool.Depot, units);
                }
            }
        }
        if (t.Template == P2TemplateKind.LaneProtection)
        {
            foreach (var req in State.EscortRequests ?? [])
                if (req.Source == t.OtherSector && req.Destination == t.Sector) req.Fulfilled = true;
        }
        if (t.Template == P2TemplateKind.WarMediation && t.Counterparty is { } a && t.OtherBanner is { } b)
        {
            foreach (var rel in State.Diplomacy ?? [])
                if ((rel.A == a && rel.B == b) || (rel.A == b && rel.B == a)) { rel.Status = Relation.Neutral; rel.ChangedAt = State.Tick; }
        }
        if (t.Status == P2TemplateStatus.Active) P2ReleaseTemplateHold(t, "Rival resolved the condition");
        t.Status = P2TemplateStatus.Solved;
        t.Solver = "Rival";
        t.ClosedTick = State.Tick;
        t.Revision++;
        EmitFact(SettlementFactKind.AgreementChanged, $"p2:tpl:{t.Id}", $"p2:tpl:{t.Id}:rival-solved:{State.Tick}",
            actor: "Rival", receiver: t.Sector.Value.ToString(), beneficiary: Banner.Freehold,
            detail: $"template={t.Template};holder_reward_unchanged=true");
        return ActionResult.Accept($"A rival resolved the condition behind {t.Template} opportunity {t.Id}; " +
            $"the opportunity closed without paying the player. Earned rewards and company record are unchanged.");
    }

    // ---------- 2B: overlapping branch qualifications, privileges and orderly exit ----------

    private string P2StandingLabel(Banner payer) => payer == Banner.Freehold ? "Freehold" : Catalog.Faction(payer).Name;

    private P2BranchQualification? P2QualificationOf(Branch branch) => State.P2Qualifications?.Find(q => q.Branch == branch);

    public bool P2HasBranchQualification(Branch branch)
    {
        var record = P2QualificationOf(branch);
        return record is { Status: BranchPrivilegeStatus.Active } && State.Tick < record.ExpiresTick;
    }

    public P2QualificationOffer P2QuoteBranchQualification(Branch branch)
    {
        var (name, privilege, responsibility) = branch switch
        {
            Branch.Prospect => ("Prospecting concession", "Paid surveys, exclusive leads and first refusal on verified deposits", "Deliver a timely verified report and respect sale or exclusivity."),
            Branch.Transit => ("Transit priority", "Premium regional postings, priority slots and +2 cr/t freight preference", "Honor frequency and loss terms; provide an alternate carrier after delay."),
            Branch.Industry => ("Industrial license", "Priority reconstruction and licensed manufacturing work", "Reserve materials and meet actual completion deadlines."),
            Branch.Security => ("Security charter", "Convoy protection, enforcement and joint patrol work", "Escort the specified ward through exposure and respect jurisdiction."),
            Branch.Diplomacy => ("Diplomatic mandatary", "Mediation, market access, arbitration and joint projects", "Honor terms and disclose conflicting agreements."),
            _ => ("Passage guidance", "Onboarding guidance only", "Complete the opening charters.")
        };
        var summary = CompanySummary(branch);
        var standing = branch == Branch.Transit ? StandingWith(Banner.Meridian) :
            branch == Branch.Prospect ? StandingWith(Banner.Vesper) :
            branch == Branch.Security ? StandingWith(Banner.Cinder) :
            branch == Branch.Industry ? StandingWith(Banner.Meridian) : StandingWith(Banner.Vesper);
        var record = P2QualificationOf(branch);
        var active = P2HasBranchQualification(branch);
        var totalVerified = (State.CompanyRecord?.Branches ?? []).Sum(b => b?.VerifiedServices ?? 0);
        var overlaps = totalVerified >= 2;
        var eligibility = new List<string>();
        var refusal = new List<string>();
        if (branch == Branch.Passage)
            refusal.Add("Passage remains guidance, not a privileged branch.");
        if (summary.VerifiedServices < 1 && !overlaps)
            refusal.Add($"No verified {branch} service or overlapping lifetime evidence yet.");
        if (summary.VerifiedServices >= 1)
            eligibility.Add($"{summary.VerifiedServices} verified {branch} service(s): {summary.LastExample ?? "company record"}");
        if (summary.VerifiedServices < 1 && overlaps)
            eligibility.Add($"Overlapping qualification from {totalVerified} lifetime verified services across branches.");
        if (Between(Banner.Freehold, branch == Branch.Transit ? Banner.Meridian : Banner.Vesper) == Relation.War &&
            branch is Branch.Transit or Branch.Diplomacy or Branch.Prospect)
            refusal.Add("Sponsor relations are at war.");
        if (standing <= StandingEmbargo)
            refusal.Add("Standing is under embargo; recover standing first.");
        var overdue = (State.P2Templates ?? []).Any(t => t.Status == P2TemplateStatus.Active &&
            (State.Tick > t.DeadlineTick || !P2TemplateExists(t))) ||
            (State.Opportunities ?? []).Any(o => o.Status == OpportunityStatus.Accepted && State.Tick > o.DeadlineTick);
        if (overdue) refusal.Add("An accepted obligation is overdue; cure or exit before accepting another privilege.");
        var blocker = refusal.Count > 0 ? string.Join(" ", refusal) : active ? "Privilege is already active; obligations continue to be checked." : null;
        var premium = 2 + (summary.VerifiedServices >= 2 ? 2 : 0) + (overlaps ? 1 : 0);
        return new(branch, name, privilege, summary.LastExample ?? $"{summary.VerifiedServices} verified services", standing,
            refusal.Count == 0, active, blocker, responsibility, string.Join("; ", eligibility),
            string.Join("; ", refusal), premium, record?.PremiumDeclined == true);
    }

    public ActionResult P2ClaimBranchQualification(Branch branch)
    {
        var offer = P2QuoteBranchQualification(branch);
        if (!offer.Eligible) return ActionResult.Reject(offer.Blocker ?? "Qualification is not eligible.");
        if (offer.Active) return ActionResult.Reject("Privilege is already active.");
        var list = State.P2Qualifications ??= [];
        var record = list.Find(q => q.Branch == branch);
        if (record is null) { record = new P2BranchQualification { Branch = branch }; list.Add(record); }
        record.Status = BranchPrivilegeStatus.Active;
        record.GrantedTick = State.Tick;
        record.ExpiresTick = State.Tick + PrivilegeTermTicks;
        record.SuspendedTick = 0;
        record.CureUntilTick = 0;
        record.PremiumPercent = offer.PremiumPercent;
        record.Evidence = offer.EligibilityReasons;
        record.Responsibility = offer.Responsibility;
        record.Blocker = null;
        EmitFact(SettlementFactKind.AgreementChanged, $"p2:qual:{branch}", $"p2:qual:{branch}:{State.Tick}",
            actor: Banner.Freehold.ToString(), receiver: branch.ToString(), beneficiary: Banner.Freehold,
            quantity: 1, detail: $"branch={branch};{offer.Privilege};standing={offer.Standing}");
        return ActionResult.Accept($"{offer.Name} accepted: {offer.Privilege}. Responsibility: {offer.Responsibility}. " +
            $"Privilege lasts only while continuing obligations are met.");
    }

    public ActionResult P2DeclineBranchQualification(Branch branch)
    {
        var offer = P2QuoteBranchQualification(branch);
        if (offer.Active && offer.Eligible) return ActionResult.Reject("An active privilege must be exited in order rather than declined.");
        var list = State.P2Qualifications ??= [];
        var record = list.Find(q => q.Branch == branch);
        if (record is null) { record = new P2BranchQualification { Branch = branch }; list.Add(record); }
        record.Status = BranchPrivilegeStatus.Declined;
        record.Blocker = "Declined; earned awards, company record and branch rewards remain intact.";
        EmitFact(SettlementFactKind.AgreementChanged, $"p2:qual:{branch}", $"p2:qual:{branch}:declined:{State.Tick}",
            actor: Banner.Freehold.ToString(), receiver: branch.ToString(), beneficiary: Banner.Freehold,
            detail: "qualification=declined;rewards_preserved=true");
        return ActionResult.Accept($"Declined {branch} privilege offer; earned awards, company record and rewards remain intact.");
    }

    public ActionResult P2ExitBranchQualification(Branch branch)
    {
        var record = P2QualificationOf(branch);
        if (record is null) return ActionResult.Reject("No qualification exists to exit.");
        record.Status = BranchPrivilegeStatus.Ended;
        record.Blocker = "Orderly exit: privileges ended without confiscating awards or company record.";
        EmitFact(SettlementFactKind.AgreementChanged, $"p2:qual:{branch}", $"p2:qual:{branch}:exit:{State.Tick}",
            actor: Banner.Freehold.ToString(), receiver: branch.ToString(), beneficiary: Banner.Freehold,
            detail: "qualification=orderly_exit;rewards_preserved=true");
        return ActionResult.Accept($"Exited {branch} privilege in order; earned rewards and company record remain intact.");
    }

    public ActionResult P2CureBranchQualification(Branch branch)
    {
        var record = P2QualificationOf(branch);
        if (record is not { Status: BranchPrivilegeStatus.Suspended } || State.Tick > record.CureUntilTick)
            return ActionResult.Reject("No cur(able) suspended qualification is inside its grace period.");
        var overdue = (State.P2Templates ?? []).Any(t => t.Template == P2TemplateKind.RelayShortage && t.Status == P2TemplateStatus.Active &&
            State.Tick > t.DeadlineTick);
        if (overdue) return ActionResult.Reject("Obligation is still overdue; cure it before restoring duty.");
        record.Status = BranchPrivilegeStatus.Active;
        record.SuspendedTick = 0;
        record.CureUntilTick = 0;
        record.ExpiresTick = Math.Max(record.ExpiresTick, State.Tick + PrivilegeTermTicks / 2);
        record.Blocker = null;
        EmitFact(SettlementFactKind.AgreementChanged, $"p2:qual:{branch}", $"p2:qual:{branch}:cured:{State.Tick}",
            actor: Banner.Freehold.ToString(), receiver: branch.ToString(), beneficiary: Banner.Freehold,
            detail: "qualification=restored");
        return ActionResult.Accept($"{branch} privilege restored after curing the missed obligation; temporary duty restored.");
    }

    private void P2GrantQualificationForTemplate(P2EdgeOpportunity t, Branch branch)
    {
        var list = State.P2Qualifications ??= [];
        var record = list.Find(q => q.Branch == branch);
        if (record is null) { record = new P2BranchQualification { Branch = branch }; list.Add(record); }
        record.Status = BranchPrivilegeStatus.Active;
        record.TemplateId = t.Id;
        record.GrantedTick = State.Tick;
        record.ExpiresTick = State.Tick + PrivilegeTermTicks;
        record.SuspendedTick = 0;
        record.CureUntilTick = 0;
        record.PremiumPercent = 3;
        record.Evidence = t.Evidence;
        record.Responsibility = t.CompletionTest;
        record.Blocker = null;
    }

    public P2PremiumOffer P2QuotePremiumOffer(Branch branch)
    {
        var offer = P2QuoteBranchQualification(branch);
        var record = P2QualificationOf(branch);
        var template = State.P2Templates?.Find(t => t.PrivilegeBranch == branch && t.Status == P2TemplateStatus.Active);
        var eligible = offer.Eligible && !(record?.PremiumDeclined == true);
        var blocker = record?.PremiumDeclined == true ? "Premium offer declined; earned rewards remain intact." :
            offer.Blocker;
        return new(branch, template?.Id ?? 0, offer.Name, offer.PremiumPercent, eligible, offer.Active,
            record?.PremiumDeclined == true, offer.EligibilityReasons, blocker, offer.Responsibility);
    }

    public ActionResult P2OfferPremiumTemplate(Branch branch, SectorId? sector = null)
    {
        P2RefreshTemplates();
        State.P2Templates ??= [];
        var existing = State.P2Templates.Find(t => t.PrivilegeBranch == branch);
        if (existing is not null)
            return existing.Status == P2TemplateStatus.Declined
                ? ActionResult.Reject("The premium offer was declined; rewards and record remain intact.")
                : ActionResult.Accept($"Premium {branch} offer already exists as opportunity {existing.Id} ({existing.Status}).");
        var target = sector ?? State.Sectors.Where(s => s.Id != Catalog.Home && s.Port is not null && Charted(s.Id) &&
                FindLane(Catalog.Home, s.Id, Banner.Freehold, false, out _, out _))
            .Select(s => s.Id).OrderBy(id => id.Value).FirstOrDefault();
        if (target == default) target = sector ?? Catalog.Home;
        var offer = P2QuoteBranchQualification(branch);
        if (!offer.Eligible) return ActionResult.Reject(offer.Blocker ?? "Branch is not qualified for a premium offer.");
        var item = new P2EdgeOpportunity
        {
            Id = P2NextId(), Episode = 1, Template = P2TemplateKind.RouteDevelopment,
            CauseKey = $"premium:{branch}:{State.Tick}", Sector = target, OtherSector = Catalog.Home,
            Sponsor = Banner.Freehold, Payer = Banner.Freehold, PayerAccount = "Freehold treasury",
            PrivilegeBranch = branch, Objective = $"Premium {branch} posting: {offer.Privilege}",
            Evidence = offer.EligibilityReasons, CompletionTest = offer.Responsibility,
            Consequences = "Premium offer declines keep earned rewards and company record intact",
            Recommendation = "Accept premium posting or decline without losing awards",
            FundingRequired = 40, Reward = 120 + offer.PremiumPercent * 10, Revision = 1,
            CreatedTick = State.Tick, AvailabilityTick = State.Tick, DeadlineTick = State.Tick + 240L * TicksPerSecond,
            Urgency = 50, Status = P2TemplateStatus.Unmet
        };
        State.P2Templates.Add(item);
        return ActionResult.Accept($"Premium {branch} offer {item.Id}: {offer.Privilege}; premium {offer.PremiumPercent}% " +
            $"and {item.Reward} cr. Decline preserves earned rewards.");
    }

    public ActionResult P2DeclinePremiumOffer(Branch branch)
    {
        var list = State.P2Qualifications ??= [];
        var record = list.Find(q => q.Branch == branch);
        if (record is null) { record = new P2BranchQualification { Branch = branch }; list.Add(record); }
        record.PremiumDeclined = true;
        record.Blocker = "Premium offer declined; earned awards and company record remain intact.";
        var summary = CompanySummary(branch);
        return ActionResult.Accept($"Declined premium {branch} offer; {summary.VerifiedServices} verified service(s) and " +
            $"all earned rewards remain intact.");
    }

    private void StepP2Qualifications()
    {
        if (State.P2Qualifications is not { Count: > 0 } list) return;
        var overdue = (State.P2Templates ?? []).Any(t => t.Template == P2TemplateKind.RelayShortage &&
            (t.Status == P2TemplateStatus.Active && State.Tick > t.DeadlineTick || t.MissedObligation)) ||
            (State.Opportunities ?? []).Any(o => o.Status == OpportunityStatus.Accepted && State.Tick > o.DeadlineTick);
        foreach (var record in list)
        {
            if (record.Status == BranchPrivilegeStatus.Active)
            {
                if (overdue)
                {
                    record.Status = BranchPrivilegeStatus.Suspended;
                    record.SuspendedTick = State.Tick;
                    record.CureUntilTick = State.Tick + PrivilegeCureTicks;
                    record.Blocker = "Continuing obligation missed; cure within the grace period or exit in order.";
                    EmitFact(SettlementFactKind.AgreementChanged, $"p2:qual:{record.Branch}",
                        $"p2:qual:{record.Branch}:suspended:{State.Tick}", actor: Banner.Freehold.ToString(),
                        receiver: record.Branch.ToString(), beneficiary: Banner.Freehold, detail: "qualification=suspended");
                }
                else if (State.Tick >= record.ExpiresTick)
                {
                    record.Status = BranchPrivilegeStatus.Ended;
                    record.Blocker = "Term ended; earned awards remain and privileges are no longer active.";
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

}

// ---------- 2C: remaining executive directives as physical actions ----------

public enum P2DirectiveKind { EmergencyOverclock, DeepScan, EmergencyMobilization, StrategicReserveRelease, EmergencyProcurement, CivilianEvacuation, BoundedRefuge }
public enum P2RefugeKind { Tow, SealedRecovery }

public sealed class P2DirectiveRecord
{
    public int Id { get; set; }
    public P2DirectiveKind Kind { get; set; }
    public SectorId Sector { get; set; }
    public long Tick { get; set; }
    public int Cost { get; set; }
    public string Detail { get; set; } = "";
}

public sealed class P2OverclockRun
{
    public int Id { get; set; }
    public SectorId Sector { get; set; }
    public long StartTick { get; set; }
    public long EndTick { get; set; }
    public int WorkPerSecond { get; set; }
    public int Wear { get; set; }
    public int LoyaltyPenalty { get; set; }
    public int ExtraAlloy { get; set; }
    public int ExtraCells { get; set; }
    public bool Active { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Note { get; set; }
}

public sealed class P2SavedBuild
{
    public SectorId Sector { get; set; }
    public YardProjectId ProjectId { get; set; }
    public Hull Hull { get; set; }
    public int Work { get; set; }
    public int WorkTarget { get; set; }
    public Load StagedInputs { get; set; }
    public Load Materials { get; set; }
    public int Price { get; set; }
    public Banner Buyer { get; set; }
    public YardPhase Phase { get; set; }
}

public sealed class P2MobilizationRun
{
    public int Id { get; set; }
    public long StartTick { get; set; }
    public long EndTick { get; set; }
    public int BonusWorkPerSecond { get; set; }
    public int CrewFillLimit { get; set; }
    public int CrewFilled { get; set; }
    public bool Active { get; set; }
    public bool PreservedCommitment { get; set; }
    public int RefusedCount { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<int>? MilitarySectors { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<P2SavedBuild>? Displaced { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Note { get; set; }
}

public sealed class P2ReserveRelease
{
    public int Id { get; set; }
    public SectorId Origin { get; set; }
    public Material Material { get; set; }
    public int Units { get; set; }
    public int UnitsDrawn { get; set; }
    public long StartTick { get; set; }
    public long EndTick { get; set; }
    public bool Active { get; set; }
    public long ClosedTick { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Note { get; set; }
}

public sealed class P2ProcurementOrder
{
    public int Id { get; set; }
    public SectorId Sector { get; set; }
    public Material Material { get; set; }
    public int Units { get; set; }
    public int UnitsFilled { get; set; }
    public int Missing { get; set; }
    public int LimitPrice { get; set; }
    public int CapPercent { get; set; }
    public int HeldCredits { get; set; }
    public long CreatedTick { get; set; }
    public long ExpiryTick { get; set; }
    public bool Active { get; set; }
    public long ClosedTick { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Note { get; set; }
}

public sealed class P2EvacuationRequest
{
    public SectorId Source { get; set; }
    public SectorId Destination { get; set; }
    public int Passengers { get; set; }
    public long RegisteredTick { get; set; }
}

public sealed class P2EvacuationRun
{
    public int Id { get; set; }
    public SectorId Source { get; set; }
    public SectorId Destination { get; set; }
    public int Passengers { get; set; }
    public ShipId Carrier { get; set; }
    public int Cost { get; set; }
    public long StartTick { get; set; }
    public long ArrivalTick { get; set; }
    public bool Active { get; set; }
    public bool Completed { get; set; }
    public bool Failed { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Note { get; set; }
}

public sealed class P2RefugeRelief
{
    public int Id { get; set; }
    public SectorId Sector { get; set; }
    public SectorId Refuge { get; set; }
    public P2RefugeKind Kind { get; set; }
    public string EpisodeKey { get; set; } = "";
    public int Funding { get; set; }
    public int SealedUnits { get; set; }
    public long CreatedTick { get; set; }
    public long CompleteTick { get; set; }
    public long ClosedTick { get; set; }
    public bool Claimed { get; set; }
    public bool Used { get; set; }
    public bool Completed { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Note { get; set; }
}

public readonly record struct P2OverclockQuote(SectorId Sector, int WorkPerSecond, int Seconds, int ExtraAlloy,
    int ExtraCells, int Wear, int LoyaltyPenalty, int AuthorityCost, string? Blocker);

public readonly record struct P2DeepScanQuote(SectorId Target, string Method, int Cost, bool UsesKit,
    SectorId? KitSource, int AuthorityCost, string? Blocker);

public readonly record struct P2MobilizationQuote(bool Eligible, IReadOnlyList<int> MilitarySectors,
    IReadOnlyList<int> RefusedSectors, int DisplacedCount, string? DisplacedDescription,
    bool PreservedCommitment, int Seconds, int BonusWorkPerSecond, int CrewFillLimit, int AuthorityCost,
    string? Blocker);

public readonly record struct P2ReserveQuote(SectorId Origin, Material Material, int Units, int Seconds,
    int AuthorityCost, string? Blocker);

public readonly record struct P2ProcurementQuote(SectorId Sector, Material Material, int Units, int Missing,
    int UnitPrice, int LimitPrice, int CapPercent, int HeldCredits, int Seconds, int AuthorityCost, string? Blocker);

public readonly record struct P2EvacuationQuote(SectorId Source, SectorId Destination, int Passengers,
    ShipId Carrier, int Cost, int EtaSeconds, int AuthorityCost, string? Blocker);

public readonly record struct P2RefugeQuote(SectorId Sector, SectorId Refuge, P2RefugeKind Kind, int Funding,
    int SealedUnits, string EpisodeKey, string? Blocker);

public sealed partial class CampaignState
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<P2DirectiveRecord>? P2Directives { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<P2OverclockRun>? P2Overclocks { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<P2MobilizationRun>? P2Mobilizations { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<P2ReserveRelease>? P2ReserveReleases { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<P2ProcurementOrder>? P2Procurements { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<P2EvacuationRequest>? P2EvacuationRequests { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<P2EvacuationRun>? P2Evacuations { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<P2RefugeRelief>? P2RefugeReliefs { get; set; }
}

public sealed partial class Campaign
{
    public const int P2OverclockSeconds = 20;
    public const int P2MobilizationSeconds = 25;
    public const int P2ProcurementSeconds = 30;
    public const int P2RefugeFunding = 50;
    public const int P2RefugeSealedUnits = 3;
    public const int P2EvacWageBase = 25;
    public const int P2EvacWagePerPassenger = 2;

    public IReadOnlyList<P2DirectiveRecord> P2DirectiveLog() => State.P2Directives ?? (IReadOnlyList<P2DirectiveRecord>)[];

    private void P2LogDirective(P2DirectiveKind kind, SectorId sector, int cost, string detail)
    {
        var list = State.P2Directives ??= [];
        list.Add(new P2DirectiveRecord { Id = P2NextId(), Kind = kind, Sector = sector, Tick = State.Tick, Cost = cost, Detail = detail });
        if (list.Count > 64) list.RemoveAt(0);
    }

    private ActionResult P2RequireAuthority(out int authority)
    {
        authority = Governance.CharterAuthority;
        return authority >= DirectiveAuthorityCost
            ? ActionResult.Accept("")
            : ActionResult.Reject($"Directive requires {DirectiveAuthorityCost} Charter Authority (have {authority}).");
    }

    // ---------- Emergency Overclock ----------

    public P2OverclockQuote P2QuoteOverclock(SectorId sector)
    {
        if (!Valid(sector) || At(sector).Port is not { Owner: Banner.Freehold, Build: { Phase: YardPhase.Building } } port)
            return new(sector, 0, P2OverclockSeconds, 2, 1, 0, 5, DirectiveAuthorityCost, "Target sector has no active Freehold shipyard build to overclock.");
        if (AssessYard(sector).Condition != YardCondition.Working)
            return new(sector, 0, P2OverclockSeconds, 2, 1, 0, 5, DirectiveAuthorityCost, "A stopped yard makes no progress; overclock refused.");
        if (State.P2Overclocks?.Any(r => r.Active && r.Sector == sector) == true)
            return new(sector, 0, P2OverclockSeconds, 2, 1, 0, 5, DirectiveAuthorityCost, "An overclock is already running at that yard.");
        var inputs = new Load(Alloy: 2, Cells: 1);
        if (!port.Stock.Covers(inputs))
            return new(sector, 0, P2OverclockSeconds, 2, 1, 0, 5, DirectiveAuthorityCost, "Emergency Overclock needs 2 Alloy and 1 Cells of extra inputs.");
        var auth = P2RequireAuthority(out _);
        if (!auth.Ok) return new(sector, 0, P2OverclockSeconds, 2, 1, 0, 5, DirectiveAuthorityCost, auth.Message);
        return new(sector, 12, P2OverclockSeconds, 2, 1, 7, 5, DirectiveAuthorityCost, null);
    }

    public ActionResult P2IssueOverclock(SectorId sector)
    {
        var quote = P2QuoteOverclock(sector);
        if (quote.Blocker is { } blocker) return ActionResult.Reject(blocker);
        var port = At(sector).Port!;
        var inputs = new Load(Alloy: quote.ExtraAlloy, Cells: quote.ExtraCells);
        port.Stock -= inputs;
        RecordStockFlow(port, Material.Alloy, StockPool.Depot, -quote.ExtraAlloy);
        RecordStockFlow(port, Material.Cells, StockPool.Depot, -quote.ExtraCells);
        Governance.CharterAuthority -= quote.AuthorityCost;
        if (State.Governance is { } gov)
        {
            foreach (var o in gov.Officers.Where(o => o.AssignedSector == sector).ToList())
                ChangeOfficerLoyalty(o, -quote.LoyaltyPenalty, "Emergency overclock", $"p2:overclock:{o.Id.Value}:{State.Tick}");
        }
        var run = new P2OverclockRun
        {
            Id = P2NextId(), Sector = sector, StartTick = State.Tick, EndTick = State.Tick + quote.Seconds * TicksPerSecond,
            WorkPerSecond = quote.WorkPerSecond, Wear = quote.Wear, LoyaltyPenalty = quote.LoyaltyPenalty,
            ExtraAlloy = quote.ExtraAlloy, ExtraCells = quote.ExtraCells, Active = true,
            Note = "finite work-rate change; stopped yards make no progress"
        };
        (State.P2Overclocks ??= []).Add(run);
        P2LogDirective(P2DirectiveKind.EmergencyOverclock, sector, quote.AuthorityCost,
            $"work=+{quote.WorkPerSecond}/s;seconds={quote.Seconds};inputs=2 Alloy+1 Cells;wear={quote.Wear};loyalty=-{quote.LoyaltyPenalty}");
        EmitFact(SettlementFactKind.ProjectChanged, $"p2:overclock:{run.Id}", $"p2:overclock:{run.Id}:{State.Tick}",
            actor: Banner.Freehold.ToString(), receiver: sector.Value.ToString(), beneficiary: Banner.Freehold,
            quantity: 1, cost: quote.AuthorityCost, material: Material.Alloy,
            detail: $"extra_inputs=2 alloy+1 cells;wear={quote.Wear};loyalty=-{quote.LoyaltyPenalty}");
        return ActionResult.Accept($"Emergency Overclock at {Spec(sector).Name}: +{quote.WorkPerSecond} work/s for " +
            $"{quote.Seconds}s from 2 Alloy + 1 Cells, wear {quote.Wear}, chief loyalty -{quote.LoyaltyPenalty}.");
    }

    // ---------- Deep Scan Sweep ----------

    public P2DeepScanQuote P2QuoteDeepScan(SectorId target)
    {
        if (!Valid(target) || !Charted(target))
            return new(target, "none", 0, false, null, DirectiveAuthorityCost, "Select a charted sector to sweep.");
        var telemetry = new RelayTelemetry();
        telemetry.Refresh(this);
        var reading = telemetry.Read(target);
        var auth = P2RequireAuthority(out _);
        if (!auth.Ok) return new(target, "none", 0, false, null, DirectiveAuthorityCost, auth.Message);
        if (reading.Live)
            return new(target, "relay", 0, false, null, DirectiveAuthorityCost, null);
        if (TryGetScoutReport(target, out _))
            return new(target, "scout", 0, false, null, DirectiveAuthorityCost, null);
        var sweep = QuoteProbeSweep(target);
        if (sweep.Blocker is null && sweep.KitSource is { } kit &&
            At(kit).Port is { Owner: Banner.Freehold, Processing.SensorKits: > 0 })
            return new(target, "kit", sweep.Price, true, kit, DirectiveAuthorityCost, null);
        if (Credits >= ScanProbePrice)
            return new(target, "probe", ScanProbePrice, false, null, DirectiveAuthorityCost, null);
        return new(target, "blocked", 0, false, null, DirectiveAuthorityCost,
            "Deep-Scan Sweep needs a functioning observation chain: live relay coverage, a fresh scout report, a paid sensor kit or a paid probe.");
    }

    public ActionResult P2IssueDeepScan(SectorId target)
    {
        var quote = P2QuoteDeepScan(target);
        if (quote.Blocker is { } blocker) return ActionResult.Reject(blocker);
        if (quote.Method == "kit" && quote.KitSource is { } kit)
            At(kit).Port!.Processing.SensorKits -= 1;
        else if (quote.Method == "probe")
        {
            Of(Banner.Freehold).Credits -= quote.Cost;
            PayCivic(EconomyEntryKind.Services, target, Banner.Freehold, EconomyAccount.Faction, quote.Cost);
        }
        Governance.CharterAuthority -= quote.AuthorityCost;
        var sector = At(target);
        foreach (var rock in sector.Rocks) rock.Scanned = true;
        State.Progress.SurveyMask = State.Progress.SurveyMask.With(target.Value);
        P2LogDirective(P2DirectiveKind.DeepScan, target, quote.AuthorityCost,
            $"method={quote.Method};cost={quote.Cost};kit={quote.UsesKit}");
        EmitFact(SettlementFactKind.SurveyObserved, $"p2:deepscan:{target.Value}", $"p2:deepscan:{target.Value}:{State.Tick}",
            actor: Banner.Freehold.ToString(), receiver: target.Value.ToString(), beneficiary: Banner.Freehold,
            quantity: 1, cost: quote.AuthorityCost, destination: target,
            detail: $"method={quote.Method};paid={quote.Cost};chain=verified");
        return ActionResult.Accept($"Deep-Scan Sweep in {Spec(target).Name} used the {quote.Method} chain" +
            (quote.Cost > 0 ? $" and paid {quote.Cost} cr." : " and revealed all seams."));
    }

    // ---------- Emergency Mobilization ----------

    private bool P2HasForeignCommission(SectorId yard) =>
        State.ForeignCommissions?.Any(c => !c.Delivered && !c.Cancelled && c.Yard == yard) == true;

    public P2MobilizationQuote P2QuoteMobilization()
    {
        var military = new List<int>();
        var refused = new List<int>();
        var displaced = new List<P2SavedBuild>();
        foreach (var sector in State.Sectors)
        {
            if (sector.Port is not { Owner: Banner.Freehold, Build: { } project } port) continue;
            var isMilitary = project.Hull is Hull.Escort or Hull.Frigate or Hull.Capital;
            var isCivilian = project.Hull is Hull.Rig or Hull.Miner or Hull.Hauler or Hull.Surveyor or Hull.Dredger or Hull.Lighter;
            if (isMilitary && project.Phase == YardPhase.Building)
            {
                if (P2HasForeignCommission(sector.Id)) refused.Add(sector.Id.Value);
                else military.Add(sector.Id.Value);
            }
            else if (isCivilian && project.Phase == YardPhase.Building && !P2HasForeignCommission(sector.Id))
                displaced.Add(new P2SavedBuild
                {
                    Sector = sector.Id, ProjectId = project.Id, Hull = project.Hull, Work = project.Work,
                    WorkTarget = project.WorkTarget, StagedInputs = project.StagedInputs, Materials = project.Materials,
                    Price = project.Price, Buyer = project.Buyer, Phase = project.Phase
                });
        }
        var preserved = refused.Count > 0 || State.ForeignCommissions?.Any(c => !c.Delivered && !c.Cancelled) == true;
        string? blocker = null;
        var auth = P2RequireAuthority(out _);
        if (!auth.Ok) blocker = auth.Message;
        else if (military.Count == 0)
            blocker = refused.Count > 0
                ? "Only signed foreign commissions are present; signed commitments are preserved and cannot be reprioritized."
                : "No uncommitted military builds are available for mobilization.";
        var description = displaced.Count == 0 ? null :
            string.Join(", ", displaced.Select(d => $"{d.Hull} at {Spec(d.Sector).Name} ({d.Work}/{d.WorkTarget})"));
        return new(blocker is null, military, refused, displaced.Count, description, preserved,
            P2MobilizationSeconds, 10, 2, DirectiveAuthorityCost, blocker);
    }

    public ActionResult P2IssueMobilization()
    {
        var quote = P2QuoteMobilization();
        if (quote.Blocker is { } blocker) return ActionResult.Reject(blocker);
        if (!quote.Eligible) return ActionResult.Reject("Mobilization is not available.");
        Governance.CharterAuthority -= quote.AuthorityCost;
        var displaced = new List<P2SavedBuild>();
        foreach (var value in quote.MilitarySectors.Select(v => new SectorId(v)))
        {
            // Partial mobilization is accepted: only uncommitted military yards receive the priority bonus.
            var port = At(value).Port;
            if (port?.Build is { Phase: YardPhase.Building } project &&
                project.Hull is Hull.Escort or Hull.Frigate or Hull.Capital)
                port.Build = project;
        }
        foreach (var sector in State.Sectors)
        {
            if (sector.Port is not { Owner: Banner.Freehold, Build: { } project } port) continue;
            if (project.Hull is not (Hull.Rig or Hull.Miner or Hull.Hauler or Hull.Surveyor or Hull.Dredger or Hull.Lighter) || project.Phase != YardPhase.Building ||
                P2HasForeignCommission(sector.Id)) continue;
            // Displace civilian work by holding its project aside; restore the exact work state when priorities restore.
            displaced.Add(new P2SavedBuild
            {
                Sector = sector.Id, ProjectId = project.Id, Hull = project.Hull, Work = project.Work,
                WorkTarget = project.WorkTarget, StagedInputs = project.StagedInputs, Materials = project.Materials,
                Price = project.Price, Buyer = project.Buyer, Phase = project.Phase
            });
            port.Build = null;
        }
        var run = new P2MobilizationRun
        {
            Id = P2NextId(), StartTick = State.Tick, EndTick = State.Tick + quote.Seconds * TicksPerSecond,
            BonusWorkPerSecond = quote.BonusWorkPerSecond, CrewFillLimit = quote.CrewFillLimit, Active = true,
            PreservedCommitment = quote.PreservedCommitment, RefusedCount = quote.RefusedSectors.Count,
            MilitarySectors = quote.MilitarySectors.ToList(), Displaced = displaced,
            Note = $"accepted={quote.MilitarySectors.Count};refused={quote.RefusedSectors.Count};signed preserved={quote.PreservedCommitment}"
        };
        (State.P2Mobilizations ??= []).Add(run);
        P2LogDirective(P2DirectiveKind.EmergencyMobilization, Catalog.Home, quote.AuthorityCost,
            $"accepted={quote.MilitarySectors.Count};refused={quote.RefusedSectors.Count};displaced={displaced.Count};preserved={quote.PreservedCommitment}");
        EmitFact(SettlementFactKind.ProjectChanged, $"p2:mobilize:{run.Id}", $"p2:mobilize:{run.Id}:{State.Tick}",
            actor: Banner.Freehold.ToString(), receiver: Catalog.Home.Value.ToString(), beneficiary: Banner.Freehold,
            quantity: quote.MilitarySectors.Count, cost: quote.AuthorityCost,
            detail: $"partial_accepted=true;refused={quote.RefusedSectors.Count};displaced={displaced.Count};signed_preserved={quote.PreservedCommitment}");
        return ActionResult.Accept($"Emergency Mobilization: +{quote.BonusWorkPerSecond} work/s on {quote.MilitarySectors.Count} " +
            $"uncommitted military build(s) for {quote.Seconds}s; {displaced.Count} civilian build(s) displaced " +
            $"(restored after), {quote.RefusedSectors.Count} signed commitment(s) preserved, recruitment priority active.");
    }

    // ---------- Strategic Reserve Release ----------

    public P2ReserveQuote P2QuoteReserveRelease(SectorId sector, Material material, int units, int seconds)
    {
        if (!Valid(sector) || At(sector).Port is not { Owner: Banner.Freehold } port)
            return new(sector, material, 0, seconds, DirectiveAuthorityCost, "Reserve release needs an owned Freehold port.");
        if (!Enum.IsDefined(material) || material is not (Material.Alloy or Material.Cells or Material.Ore or Material.Ice))
            return new(sector, material, 0, seconds, DirectiveAuthorityCost, "Choose a tradeable reserve commodity.");
        if (units is < 1 or > 24) return new(sector, material, 0, seconds, DirectiveAuthorityCost, "Choose 1–24 t for a reserve release.");
        if (seconds is < 10 or > 120) return new(sector, material, 0, seconds, DirectiveAuthorityCost, "Choose a 10–120s release window.");
        if (port.Stock[material] < units)
            return new(sector, material, Math.Min(port.Stock[material], units), seconds, DirectiveAuthorityCost,
                $"Depot has only {port.Stock[material]} t {material} reserved.");
        var auth = P2RequireAuthority(out _);
        return new(sector, material, units, seconds, DirectiveAuthorityCost, auth.Ok ? null : auth.Message);
    }

    public ActionResult P2ReleaseStrategicReserve(SectorId sector, Material material, int units, int seconds)
    {
        var quote = P2QuoteReserveRelease(sector, material, units, seconds);
        if (quote.Blocker is { } blocker) return ActionResult.Reject(blocker);
        var port = At(sector).Port!;
        port.Stock = port.Stock.Add(material, -units);
        RecordStockFlow(port, material, StockPool.Depot, -units);
        Governance.CharterAuthority -= quote.AuthorityCost;
        var release = new P2ReserveRelease
        {
            Id = P2NextId(), Origin = sector, Material = material, Units = units, UnitsDrawn = 0,
            StartTick = State.Tick, EndTick = State.Tick + seconds * TicksPerSecond, Active = true,
            Note = $"named release {units} t {material} from {Spec(sector).Name}"
        };
        (State.P2ReserveReleases ??= []).Add(release);
        P2LogDirective(P2DirectiveKind.StrategicReserveRelease, sector, quote.AuthorityCost,
            $"units={units};material={material};seconds={seconds}");
        EmitFact(SettlementFactKind.AgreementChanged, $"p2:reserve:{release.Id}", $"p2:reserve:{release.Id}:release:{State.Tick}",
            actor: Banner.Freehold.ToString(), receiver: sector.Value.ToString(), beneficiary: Banner.Freehold,
            quantity: units, cost: quote.AuthorityCost, material: material,
            detail: $"duration={seconds}s;window_end={release.EndTick}");
        return ActionResult.Accept($"Strategic Reserve Release {release.Id}: {units} t {material} from " +
            $"{Spec(sector).Name} authorised for {seconds}s (window closes tick {release.EndTick}).");
    }

    public ActionResult P2DrawReserve(int id, SectorId destination, int units)
    {
        if (State.P2ReserveReleases?.Find(r => r.Id == id) is not { } release)
            return ActionResult.Reject("Select an active reserve release.");
        if (!release.Active) return ActionResult.Reject("That reserve release is closed.");
        if (State.Tick > release.EndTick) return ActionResult.Reject("The reserve release window has expired.");
        if (!Valid(destination) || At(destination).Port is not { Owner: Banner.Freehold } dest)
            return ActionResult.Reject("Reserve draw needs an owned Freehold destination port.");
        var remaining = release.Units - release.UnitsDrawn;
        if (units <= 0 || units > remaining)
            return ActionResult.Reject($"Choose 1 to {remaining} unreserved tonnes.");
        if (AvailableCapacity(destination, false) < units)
            return ActionResult.Reject("Destination depot lacks room for the reserve draw.");
        dest.Stock = dest.Stock.Add(release.Material, units);
        RecordStockFlow(dest, release.Material, StockPool.Depot, units);
        release.UnitsDrawn += units;
        EmitFact(SettlementFactKind.AgreementChanged, $"p2:reserve:{release.Id}",
            $"p2:reserve:{release.Id}:draw:{State.Tick}:{release.UnitsDrawn}",
            actor: Banner.Freehold.ToString(), receiver: destination.Value.ToString(), beneficiary: Banner.Freehold,
            quantity: units, material: release.Material,
            detail: $"drawn_total={release.UnitsDrawn};remaining={release.Units - release.UnitsDrawn}");
        return ActionResult.Accept($"Drew {units} t {release.Material} from Strategic Reserve Release {release.Id} " +
            $"to {Spec(destination).Name}; {(release.Units - release.UnitsDrawn)} t remain authorised.");
    }

    // ---------- Emergency Procurement ----------

    public int P2MissingInputs(SectorId sector, Material material)
    {
        if (!Valid(sector) || At(sector).Port is not { Build: { Phase: YardPhase.AwaitingFunding } project } port) return 0;
        return Math.Max(0, project.Materials[material] - project.StagedInputs[material] - port.Stock[material]);
    }

    public P2ProcurementQuote P2QuoteProcurement(SectorId sector, Material material, int units, int premiumCapPercent)
    {
        if (!Valid(sector) || At(sector).Port is not { Owner: Banner.Freehold, Build: { Phase: YardPhase.AwaitingFunding } port } ||
            !Enum.IsDefined(material) || material is not (Material.Alloy or Material.Cells or Material.Ore or Material.Ice))
            return new(sector, material, 0, 0, 0, 0, premiumCapPercent, 0, P2ProcurementSeconds, DirectiveAuthorityCost,
                "Emergency Procurement needs an owned Freehold yard awaiting inputs and a tradeable material.");
        if (premiumCapPercent is < 0 or > 100)
            return new(sector, material, 0, 0, 0, 0, premiumCapPercent, 0, P2ProcurementSeconds, DirectiveAuthorityCost,
                "Premium cap must be 0–100%.");
        var missing = P2MissingInputs(sector, material);
        if (missing <= 0)
            return new(sector, material, 0, 0, 0, 0, premiumCapPercent, 0, P2ProcurementSeconds, DirectiveAuthorityCost,
                $"No missing {material}; limit orders only cover actual missing inputs.");
        if (units < 1 || units > missing)
            return new(sector, material, units, missing, 0, 0, premiumCapPercent, 0, P2ProcurementSeconds, DirectiveAuthorityCost,
                $"Order must be 1–{missing} t of actual missing {material}.");
        var basePrice = P2BasePrice(material);
        var limit = Math.Max(1, basePrice * (100 + premiumCapPercent) / 100);
        var ask = basePrice + 4;
        var hold = units * limit;
        var auth = P2RequireAuthority(out _);
        if (!auth.Ok)
            return new(sector, material, units, missing, ask, limit, premiumCapPercent, hold, P2ProcurementSeconds, DirectiveAuthorityCost, auth.Message);
        if (Of(Banner.Freehold).Credits < hold)
            return new(sector, material, units, missing, ask, limit, premiumCapPercent, hold, P2ProcurementSeconds, DirectiveAuthorityCost,
                $"Emergency Procurement needs {hold:N0} cr held for the capped limit order.");
        return new(sector, material, units, missing, ask, limit, premiumCapPercent, hold, P2ProcurementSeconds, DirectiveAuthorityCost,
            ask > limit ? $"Market ask {ask} cr exceeds the capped limit {limit}; the order can be placed but will not fill." : null);
    }

    public ActionResult P2PlaceProcurement(SectorId sector, Material material, int units, int premiumCapPercent)
    {
        var quote = P2QuoteProcurement(sector, material, units, premiumCapPercent);
        // A capped order below market is still placeable; only structural blockers stop placement.
        if (quote.Blocker is { } blocker && !blocker.StartsWith("Market ask", StringComparison.Ordinal))
            return ActionResult.Reject(blocker);
        Governance.CharterAuthority -= quote.AuthorityCost;
        Of(Banner.Freehold).Credits = checked(Of(Banner.Freehold).Credits - quote.HeldCredits);
        var order = new P2ProcurementOrder
        {
            Id = P2NextId(), Sector = sector, Material = material, Units = units, UnitsFilled = 0,
            Missing = quote.Missing, LimitPrice = quote.LimitPrice, CapPercent = premiumCapPercent,
            HeldCredits = quote.HeldCredits, CreatedTick = State.Tick,
            ExpiryTick = State.Tick + P2ProcurementSeconds * TicksPerSecond, Active = true,
            Note = quote.Blocker ?? "capped premium limit order"
        };
        (State.P2Procurements ??= []).Add(order);
        P2LogDirective(P2DirectiveKind.EmergencyProcurement, sector, quote.AuthorityCost,
            $"units={units};material={material};limit={quote.LimitPrice};cap={premiumCapPercent}%;held={quote.HeldCredits}");
        EmitFact(SettlementFactKind.ProjectChanged, $"p2:procure:{order.Id}", $"p2:procure:{order.Id}:placed:{State.Tick}",
            actor: Banner.Freehold.ToString(), receiver: sector.Value.ToString(), beneficiary: Banner.Freehold,
            quantity: units, cost: quote.AuthorityCost, material: material,
            detail: $"limit={quote.LimitPrice};cap={premiumCapPercent}%;held={quote.HeldCredits};missing={quote.Missing}");
        return ActionResult.Accept($"Emergency Procurement order {order.Id}: {units} t {material} for {Spec(sector).Name}, " +
            $"capped at {quote.LimitPrice} cr/t ({premiumCapPercent}% premium), {quote.HeldCredits:N0} cr held; delivery only on actual receipt.");
    }

    // ---------- Civilian Evacuation (Phase 5 hook or blocker) ----------

    public ActionResult P2RegisterEvacuees(SectorId source, SectorId destination, int passengers)
    {
        if (!Valid(source) || !Valid(destination) || source == destination || passengers is < 1 or > 200)
            return ActionResult.Reject("Register 1–200 passengers with distinct source and destination sectors.");
        var population = State.Settlements?.Find(s => s.Sector == source)?.Population ?? 0;
        if (population < passengers)
            return ActionResult.Reject($"Phase 5 passenger list exceeds actual settlement population ({population}).");
        var list = State.P2EvacuationRequests ??= [];
        var request = list.Find(r => r.Source == source && r.Destination == destination);
        if (request is null) { request = new P2EvacuationRequest { Source = source, Destination = destination }; list.Add(request); }
        request.Passengers = passengers;
        request.RegisteredTick = State.Tick;
        return ActionResult.Accept($"Registered {passengers} actual passengers at {Spec(source).Name} for " +
            $"{Spec(destination).Name} through the Phase 5 evacuation hook.");
    }

    public P2EvacuationQuote P2QuoteEvacuation(SectorId source, SectorId destination)
    {
        if (State.P2EvacuationRequests?.Find(r => r.Source == source && r.Destination == destination) is not { Passengers: > 0 } request)
            return new(source, destination, 0, default, 0, 0, DirectiveAuthorityCost,
                "Civilian Evacuation requires actual passengers and a destination from the 5C passenger system (no Phase 5 hook registered).");
        if (At(source).Port is null || !At(source).Port!.Has(Facility.Relay))
            return new(source, destination, request.Passengers, default, 0, 0, DirectiveAuthorityCost,
                "Evacuation source must be an inhabited settlement with a relay.");
        if (!Valid(destination) || At(destination).Port is not { Owner: Banner.Freehold, Integrity: > 0 } dest)
            return new(source, destination, request.Passengers, default, 0, 0, DirectiveAuthorityCost,
                "Evacuation destination must be an owned Freehold port.");
        var auth = P2RequireAuthority(out _);
        if (!auth.Ok) return new(source, destination, request.Passengers, default, 0, 0, DirectiveAuthorityCost, auth.Message);
        var cost = P2EvacWageBase + request.Passengers * P2EvacWagePerPassenger;
        if (Credits < cost)
            return new(source, destination, request.Passengers, default, cost, 0, DirectiveAuthorityCost,
                $"Evacuation wages need {cost:N0} cr.");
        Ship? best = null;
        var bestEta = int.MaxValue;
        foreach (var ship in State.Ships)
        {
            if (!ship.Alive || ship.Banner != Banner.Freehold || ship.TransitSeconds > 0 || ship.Crew < ship.RequiredCrew ||
                ship.Capacity < request.Passengers || ship.Freight is not null || ship.Shipment is not null ||
                ship.Posting is not null || ship.Withdrawal is not null) continue;
            if (!FindLane(ship.Sector, source, Banner.Freehold, false, out _, out var pickup) ||
                !FindLane(source, destination, Banner.Freehold, false, out _, out var delivery)) continue;
            if (ship.Id != State.Flagship && pickup + delivery > ship.Fuel) continue;
            var eta = (pickup + delivery) * Math.Max(4, LaneTravelSeconds(ship));
            if (eta >= bestEta) continue;
            bestEta = eta;
            best = ship;
        }
        if (best is null)
            return new(source, destination, request.Passengers, default, cost, 0, DirectiveAuthorityCost,
                $"No capable available carrier can move {request.Passengers} passengers through an open route.");
        return new(source, destination, request.Passengers, best.Id, cost, bestEta, DirectiveAuthorityCost, null);
    }

    public ActionResult P2IssueEvacuation(SectorId source, SectorId destination)
    {
        var quote = P2QuoteEvacuation(source, destination);
        if (quote.Blocker is { } blocker) return ActionResult.Reject(blocker);
        Governance.CharterAuthority -= quote.AuthorityCost;
        Of(Banner.Freehold).Credits = checked(Of(Banner.Freehold).Credits - quote.Cost);
        if (At(destination).Port is { } dest) dest.Funds = checked(dest.Funds + quote.Cost);
        RecordEconomy(EconomyEntryKind.CrewPay, source, Banner.Freehold, EconomyAccount.Faction, EconomyAccount.Exchange, quote.Cost);
        var run = new P2EvacuationRun
        {
            Id = P2NextId(), Source = source, Destination = destination, Passengers = quote.Passengers,
            Carrier = quote.Carrier, Cost = quote.Cost, StartTick = State.Tick,
            ArrivalTick = State.Tick + quote.EtaSeconds * TicksPerSecond, Active = true,
            Note = "passengers reserved through the shared dispatcher"
        };
        (State.P2Evacuations ??= []).Add(run);
        P2LogDirective(P2DirectiveKind.CivilianEvacuation, source, quote.AuthorityCost,
            $"passengers={quote.Passengers};destination={destination};carrier={quote.Carrier.Value};cost={quote.Cost}");
        EmitFact(SettlementFactKind.PersonnelChanged, $"p2:evac:{run.Id}", $"p2:evac:{run.Id}:dispatch:{State.Tick}",
            actor: Banner.Freehold.ToString(), receiver: destination.Value.ToString(), beneficiary: Banner.Freehold,
            quantity: quote.Passengers, cost: quote.Cost, ship: quote.Carrier, origin: source, destination: destination,
            detail: "evacuation=dispatched;phase5_hook=true");
        return ActionResult.Accept($"Civilian Evacuation {run.Id}: {quote.Passengers} actual passengers reserved from " +
            $"{Spec(source).Name} to {Spec(destination).Name} on {Find(quote.Carrier)?.Name}; " +
            $"wages {quote.Cost} cr paid; arrival in {quote.EtaSeconds}s.");
    }

    // ---------- Bounded one-use refuge relief ----------

    private SectorId? P2RefugeTarget(SectorId from)
    {
        SectorId? best = null;
        var bestHops = int.MaxValue;
        foreach (var sector in State.Sectors)
        {
            if (sector.Id == from || sector.Port is not { Owner: Banner.Freehold, Integrity: > 0 } refugePort ||
                !refugePort.Has(Facility.Exchange) ||
                !FindLane(from, sector.Id, Banner.Freehold, false, out _, out var hops)) continue;
            if (hops >= bestHops) continue;
            bestHops = hops;
            best = sector.Id;
        }
        return best;
    }

    private bool P2Stranded(SectorId sector)
    {
        if (Credits < 40) return true;
        foreach (var other in State.Sectors)
        {
            if (other.Id == sector || other.Port is not { Owner: Banner.Freehold } || !Accessible(Banner.Freehold, other.Id)) continue;
            if (FindLane(Flagship.Sector, other.Id, Banner.Freehold, false, out _, out _)) return false;
        }
        return true;
    }

    public P2RefugeQuote P2QuoteRefugeRelief(SectorId sector)
    {
        if (!Valid(sector)) sector = Flagship.Sector;
        var key = $"{Of(Banner.Freehold).Losses}:{State.Progress.LastRecovery?.At ?? 0}";
        if (State.Revocation is not null)
            return new(sector, default, P2RefugeKind.SealedRecovery, 0, 0, key, "Charter is revoked; refuge relief is unavailable and the revocation clock remains final.");
        if (Of(Banner.Freehold).Losses <= 0)
            return new(sector, default, P2RefugeKind.SealedRecovery, 0, 0, key, "No Freehold loss episode exists to relieve.");
        if (State.P2RefugeReliefs?.Any(r => r.EpisodeKey == key && (r.Used || r.Claimed)) == true)
            return new(sector, default, P2RefugeKind.SealedRecovery, 0, 0, key, "The bounded one-use refuge relief was already claimed for this loss episode.");
        if (!P2Stranded(sector))
            return new(sector, default, P2RefugeKind.SealedRecovery, 0, 0, key, "Company still has a usable supplier or route; refuge relief is not offered.");
        if (P2RefugeTarget(sector) is not { } refuge)
            return new(sector, default, P2RefugeKind.SealedRecovery, 0, 0, key, "No reachable Freehold refuge port can fund the tow.");
        if (At(refuge).Port is not { Funds: >= P2RefugeFunding } fundingPort)
            return new(sector, refuge, P2RefugeKind.SealedRecovery, 0, 0, key, $"Refuge port cannot fund the {P2RefugeFunding} cr tow.");
        return new(sector, refuge, P2RefugeKind.SealedRecovery, P2RefugeFunding, P2RefugeSealedUnits, key, null);
    }

    public ActionResult P2ClaimRefugeRelief(SectorId sector, P2RefugeKind kind = P2RefugeKind.SealedRecovery)
    {
        var quote = P2QuoteRefugeRelief(sector);
        if (quote.Blocker is { } blocker) return ActionResult.Reject(blocker);
        var relief = new P2RefugeRelief
        {
            Id = P2NextId(), Sector = quote.Sector, Refuge = quote.Refuge, Kind = kind, EpisodeKey = quote.EpisodeKey,
            Funding = quote.Funding, SealedUnits = quote.SealedUnits, CreatedTick = State.Tick,
            CompleteTick = State.Tick + 15L * TicksPerSecond, Claimed = true, Used = true,
            Note = "bounded one-use relief: explicit funding, sealed non-transferable cargo, no Authority or reputation cost"
        };
        (State.P2RefugeReliefs ??= []).Add(relief);
        P2LogDirective(P2DirectiveKind.BoundedRefuge, quote.Sector, 0,
            $"kind={kind};funding={quote.Funding};sealed={quote.SealedUnits};episode={quote.EpisodeKey}");
        EmitFact(SettlementFactKind.AgreementChanged, $"p2:refuge:{relief.Id}", $"p2:refuge:{relief.Id}:claim:{State.Tick}",
            actor: Banner.Freehold.ToString(), receiver: quote.Refuge.Value.ToString(), beneficiary: Banner.Freehold,
            quantity: quote.SealedUnits, cost: quote.Funding, origin: quote.Sector, destination: quote.Refuge,
            detail: $"kind={kind};one_use=true;sealed=true;episode={quote.EpisodeKey}");
        return ActionResult.Accept($"Refuge relief {relief.Id} ({kind}) claimed for {Spec(quote.Sector).Name}: " +
            $"explicit funding {quote.Funding} cr and {quote.SealedUnits} t sealed cargo, delivered only to " +
            $"{Spec(quote.Refuge).Name}; one use per loss episode, no Authority or reputation needed.");
    }

    // ---------- step for 2C ----------

    private int CloseP2Procurement(P2ProcurementOrder order)
    {
        var refund = order.HeldCredits;
        order.HeldCredits = 0;
        order.Active = false;
        order.ClosedTick = State.Tick;
        if (refund > 0)
        {
            Of(Banner.Freehold).Credits = checked(Of(Banner.Freehold).Credits + refund);
            RecordEconomy(EconomyEntryKind.FreightRelease, order.Sector, Banner.Freehold, EconomyAccount.Escrow,
                EconomyAccount.Faction, refund);
        }
        return refund;
    }

    private void StepP2Directives()
    {
        if (State.P2Overclocks is { Count: > 0 } overclocks)
        {
            foreach (var run in overclocks)
            {
                if (!run.Active) continue;
                if (State.Tick >= run.EndTick)
                {
                    run.Active = false;
                    run.Note = "Overclock ended; yard restored to normal work rate.";
                    continue;
                }
                if (At(run.Sector).Port is not { Owner: Banner.Freehold, Build: { Phase: YardPhase.Building } project } port) continue;
                if (AssessYard(run.Sector).Condition != YardCondition.Working)
                {
                    run.Note = "Stopped yard made no progress this tick.";
                    continue;
                }
                var work = Math.Min(project.WorkTarget, project.Work + run.WorkPerSecond);
                port.Build = project with { Work = work, Phase = work == project.WorkTarget ? YardPhase.ReadyToLaunch : YardPhase.Building };
            }
        }
        if (State.P2Mobilizations is { Count: > 0 } mobilizations)
        {
            foreach (var run in mobilizations)
            {
                if (!run.Active) continue;
                if (State.Tick >= run.EndTick)
                {
                    // Restore exact displaced civilian work and close the priority window.
                    foreach (var saved in run.Displaced ?? [])
                    {
                        if (At(saved.Sector).Port is not { Owner: Banner.Freehold } port) continue;
                        if (port.Build is null && saved.Buyer == Banner.Freehold && saved.Phase == YardPhase.Building)
                        {
                            var restored = new YardProject(new YardProjectId(saved.ProjectId.Value), saved.Buyer, saved.Hull,
                                saved.Materials, saved.Price, saved.WorkTarget, saved.Work, saved.Phase)
                            { StagedInputs = saved.StagedInputs };
                            port.Build = restored;
                        }
                    }
                    run.Active = false;
                    run.Note = "Priorities restored; displaced civilian work resumed from its saved progress.";
                    EmitFact(SettlementFactKind.ProjectChanged, $"p2:mobilize:{run.Id}", $"p2:mobilize:{run.Id}:restored:{State.Tick}",
                        actor: Banner.Freehold.ToString(), receiver: Catalog.Home.Value.ToString(), beneficiary: Banner.Freehold,
                        quantity: run.Displaced?.Count ?? 0, detail: "priorities_restored=true;signed_preserved=true");
                    continue;
                }
                foreach (var value in run.MilitarySectors ?? [])
                {
                    var sectorId = new SectorId(value);
                    if (At(sectorId).Port is not { Owner: Banner.Freehold, Build: { Phase: YardPhase.Building } project } port) continue;
                    if (project.Hull is not (Hull.Escort or Hull.Frigate or Hull.Capital)) continue;
                    var work = Math.Min(project.WorkTarget, project.Work + run.BonusWorkPerSecond);
                    port.Build = project with { Work = work, Phase = work == project.WorkTarget ? YardPhase.ReadyToLaunch : YardPhase.Building };
                }
                if (run.CrewFilled < run.CrewFillLimit)
                {
                    foreach (var ship in State.Ships)
                    {
                        if (!ship.Alive || ship.Banner != Banner.Freehold || ship.Crew >= ship.RequiredCrew) continue;
                        if (At(ship.Sector).Port is not { Owner: Banner.Freehold } port || !Accessible(Banner.Freehold, ship.Sector)) continue;
                        if (Credits < 20 || (long)port.Funds + 20 > int.MaxValue) continue;
                        Of(Banner.Freehold).Credits -= 20;
                        port.Funds += 20;
                        ship.Crew++;
                        RecordEconomy(EconomyEntryKind.CrewRecruitment, ship.Sector, Banner.Freehold, EconomyAccount.Faction,
                            EconomyAccount.Exchange, 20, ship: ship.Id);
                        run.CrewFilled++;
                        break;
                    }
                }
            }
        }
        if (State.P2ReserveReleases is { Count: > 0 } releases)
        {
            foreach (var release in releases)
            {
                if (!release.Active) continue;
                if (State.Tick < release.EndTick) continue;
                var remaining = release.Units - release.UnitsDrawn;
                if (remaining > 0)
                {
                    if (At(release.Origin).Port is not { Owner: Banner.Freehold } port) continue;
                    if (AvailableCapacity(release.Origin, false) < remaining) { release.Note = "Unused reserve awaiting depot space for return."; continue; }
                    port.Stock = port.Stock.Add(release.Material, remaining);
                    RecordStockFlow(port, release.Material, StockPool.Depot, remaining);
                    release.Note = $"Window closed; {remaining} t unused reserve returned to origin.";
                }
                else release.Note = "Window closed; named amount fully drawn.";
                release.Active = false;
                release.ClosedTick = State.Tick;
                EmitFact(SettlementFactKind.AgreementChanged, $"p2:reserve:{release.Id}", $"p2:reserve:{release.Id}:closed:{State.Tick}",
                    actor: Banner.Freehold.ToString(), receiver: release.Origin.Value.ToString(), beneficiary: Banner.Freehold,
                    quantity: remaining, material: release.Material, detail: $"drawn={release.UnitsDrawn};returned={remaining}");
            }
        }
        if (State.P2Procurements is { Count: > 0 } orders)
        {
            foreach (var order in orders)
            {
                if (!order.Active) continue;
                if (State.Tick >= order.ExpiryTick)
                {
                    var refund = CloseP2Procurement(order);
                    order.Note = order.Note!.Contains("expired", StringComparison.Ordinal) ? order.Note : $"{order.Note}; expired; unspent {refund} cr refunded";
                    continue;
                }
                var need = order.Units - order.UnitsFilled;
                if (need <= 0) continue;
                if (At(order.Sector).Port is not { Owner: Banner.Freehold } dest) continue;
                var ask = P2BasePrice(order.Material) + 4;
                if (ask > order.LimitPrice) continue; // capped premium limit order does not fill above its cap
                foreach (var source in State.Sectors)
                {
                    if (source.Id == order.Sector || source.Port is not { } port || !Accessible(Banner.Freehold, source.Id)) continue;
                    var stock = port.MarketStock[order.Material];
                    if (stock <= 0) continue;
                    var room = AvailableCapacity(order.Sector, false);
                    var take = Math.Min(need, Math.Min(stock, room));
                    if (take <= 0) continue;
                    port.MarketStock = port.MarketStock.Add(order.Material, -take);
                    RecordStockFlow(port, order.Material, StockPool.Exchange, -take);
                    dest.Stock = dest.Stock.Add(order.Material, take);
                    RecordStockFlow(dest, order.Material, StockPool.Depot, take);
                    var cost = Math.Min(order.HeldCredits, take * ask);
                    order.HeldCredits -= cost;
                    order.UnitsFilled += take;
                    port.Funds = checked(port.Funds + cost);
                    RecordEconomy(EconomyEntryKind.Services, order.Sector, Banner.Freehold, EconomyAccount.Escrow,
                        EconomyAccount.Exchange, cost, material: order.Material, units: take);
                    EmitFact(SettlementFactKind.ProjectChanged, $"p2:procure:{order.Id}",
                        $"p2:procure:{order.Id}:fill:{State.Tick}:{order.UnitsFilled}",
                        actor: Banner.Freehold.ToString(), receiver: order.Sector.Value.ToString(), beneficiary: Banner.Freehold,
                        quantity: take, cost: cost, origin: source.Id, destination: order.Sector, material: order.Material,
                        detail: $"filled={order.UnitsFilled}/{order.Units};limit={order.LimitPrice};ask={ask}");
                    break;
                }
                if (order.UnitsFilled >= order.Units)
                {
                    var refund = CloseP2Procurement(order);
                    order.Note = $"Fulfilled {order.Units}/{order.Units} at or below limit {order.LimitPrice}; {refund} cr returned.";
                }
            }
        }
        if (State.P2Evacuations is { Count: > 0 } evacs)
        {
            foreach (var run in evacs)
            {
                if (!run.Active) continue;
                if (State.Tick < run.ArrivalTick) continue;
                if (Find(run.Carrier) is not { Alive: true, Banner: Banner.Freehold })
                {
                    run.Active = false;
                    run.Failed = true;
                    run.Note = "Carrier lost before passengers arrived; reservations closed.";
                    continue;
                }
                var source = Settlement(run.Source);
                var destination = Settlement(run.Destination);
                var moved = Math.Min(run.Passengers, source.Population);
                source.Population -= moved;
                destination.Population += moved;
                source.RecentCauses.Add($"Evacuated {moved} civilians to {Spec(run.Destination).Name}");
                destination.RecentCauses.Add($"Received {moved} evacuated civilians from {Spec(run.Source).Name}");
                while (source.RecentCauses.Count > 8) source.RecentCauses.RemoveAt(0);
                while (destination.RecentCauses.Count > 8) destination.RecentCauses.RemoveAt(0);
                run.Active = false;
                run.Completed = true;
                run.Note = $"Delivered {moved} of {run.Passengers} passengers to {Spec(run.Destination).Name}.";
                EmitFact(SettlementFactKind.PersonnelChanged, $"p2:evac:{run.Id}", $"p2:evac:{run.Id}:arrived:{State.Tick}",
                    actor: Banner.Freehold.ToString(), receiver: run.Destination.Value.ToString(), beneficiary: Banner.Freehold,
                    quantity: moved, cost: run.Cost, ship: run.Carrier, origin: run.Source, destination: run.Destination,
                    detail: $"passengers={run.Passengers};moved={moved};evacuation=completed");
            }
        }
        if (State.P2RefugeReliefs is { Count: > 0 } reliefs)
        {
            foreach (var relief in reliefs)
            {
                if (!relief.Used || relief.Completed || State.Tick < relief.CompleteTick) continue;
                var refuge = At(relief.Refuge).Port;
                if (refuge is not { Owner: Banner.Freehold } || refuge.Funds < relief.Funding)
                {
                    relief.Note = "Refuge funding unavailable at completion; job awaits funding.";
                    continue;
                }
                var delivered = Math.Min(relief.SealedUnits, Math.Max(0, refuge.WarehouseCapacity - refuge.Stock.Total - ReservedCapacity(relief.Refuge, false)));
                if (delivered > 0)
                {
                    refuge.Stock = refuge.Stock.Add(Material.Cells, delivered);
                    RecordStockFlow(refuge, Material.Cells, StockPool.Depot, delivered);
                    RecordEconomy(EconomyEntryKind.CharterReward, relief.Refuge, Banner.Freehold, EconomyAccount.Natural,
                        EconomyAccount.Depot, material: Material.Cells, units: delivered);
                }
                refuge.Funds -= relief.Funding;
                Of(Banner.Freehold).Credits = checked(Of(Banner.Freehold).Credits + relief.Funding);
                RecordEconomy(EconomyEntryKind.CharterReward, relief.Refuge, Banner.Freehold, EconomyAccount.Natural,
                    EconomyAccount.Faction, relief.Funding);
                relief.Completed = true;
                relief.ClosedTick = State.Tick;
                relief.Note = $"Sealed recovery delivered {delivered} t to refuge depot only; explicit funding {relief.Funding} cr paid; one use consumed.";
                EmitFact(SettlementFactKind.RescueCompleted, $"p2:refuge:{relief.Id}", $"p2:refuge:{relief.Id}:done:{State.Tick}",
                    actor: Banner.Freehold.ToString(), receiver: relief.Refuge.Value.ToString(), beneficiary: Banner.Freehold,
                    quantity: delivered, cost: relief.Funding, origin: relief.Sector, destination: relief.Refuge,
                    material: Material.Cells, detail: "refuge_relief=completed;sealed=true;one_use=true");
            }
        }
    }

}

// ---------- 2D: repeat supply and purchasing agreements ----------

public enum P2TrancheStatus { Booked, Dispatched, Delivered, PartiallyFilled, Interrupted, Cancelled }

public sealed class P2RepeatAgreement
{
    public int Id { get; set; }
    public Banner Sponsor { get; set; }
    public Banner Payer { get; set; }
    public string PayerAccount { get; set; } = "Freehold treasury";
    public SectorId Supplier { get; set; }
    public SectorId Destination { get; set; }
    public SectorId Origin { get; set; }
    public Material Material { get; set; }
    public int TrancheUnits { get; set; }
    public int PricePerUnit { get; set; }
    public int PriceCap { get; set; }
    public bool Indexed { get; set; }
    public string Quality { get; set; } = "standard";
    public long FrequencyTicks { get; set; }
    public long GraceTicks { get; set; }
    public int PeriodsTotal { get; set; }
    public int PeriodsScheduled { get; set; }
    public long NextDueTick { get; set; }
    public int MinimumReserve { get; set; }
    public int Collateral { get; set; }
    public int TerminationPenalty { get; set; }
    public int BudgetCap { get; set; }
    public int BudgetSpent { get; set; }
    public bool QueueRepeats { get; set; }
    public bool Active { get; set; }
    public bool Declined { get; set; }
    public long CreatedTick { get; set; }
    public long ClosedTick { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Note { get; set; }
}

public sealed class P2RepeatTranche
{
    public int Id { get; set; }
    public int AgreementId { get; set; }
    public int Period { get; set; }
    public SectorId Supplier { get; set; }
    public SectorId Destination { get; set; }
    public Material Material { get; set; }
    public int Units { get; set; }
    public int UnitsFilled { get; set; }
    public int UnitPrice { get; set; }
    public int HeldCredits { get; set; }
    public long BookedTick { get; set; }
    public long DeadlineTick { get; set; }
    public long EtaTick { get; set; }
    public long ClosedTick { get; set; }
    public P2TrancheStatus Status { get; set; }
    public bool Interrupted { get; set; }
    public bool QueueRepeats { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public ShipId? Carrier { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public SectorId? LaneSource { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public SectorId? LaneDestination { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ShipmentKey { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Note { get; set; }
}

public readonly record struct P2RepeatQuote(int PricePerPeriod, int TotalCommitment, int FutureExposure,
    long PeriodTicks, int Periods, int TerminationPenalty, int Collateral, bool FirstRefusal, string? Blocker);

public readonly record struct P2RenewalQuote(bool FirstRefusal, int Standing, int UnitPrice, int Deliveries, string? Blocker);

public sealed partial class CampaignState
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<P2RepeatAgreement>? P2RepeatAgreements { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<P2RepeatTranche>? P2RepeatTranches { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<string, int>? P2UsedShipments { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<int, int>? P2SupplierDeliveries { get; set; }
}

public sealed partial class Campaign
{
    public IReadOnlyList<P2RepeatAgreement> P2Agreements => State.P2RepeatAgreements ?? (IReadOnlyList<P2RepeatAgreement>)[];

    public IReadOnlyList<P2RepeatTranche> P2Tranches => State.P2RepeatTranches ?? (IReadOnlyList<P2RepeatTranche>)[];

    public P2RepeatAgreement? P2FindAgreement(int id) => State.P2RepeatAgreements?.Find(a => a.Id == id);

    public P2RepeatTranche? P2FindTranche(int id) => State.P2RepeatTranches?.Find(t => t.Id == id);

    private int P2SupplierReliability(SectorId supplier) =>
        State.P2SupplierDeliveries?.GetValueOrDefault(supplier.Value) ?? 0;

    public P2RepeatQuote P2QuoteRepeatAgreement(SectorId supplier, SectorId destination, Material material,
        int units, int pricePerUnit, int periods, int periodSeconds, int graceSeconds, int collateral = 0,
        int minReserve = 0, int priceCap = 0)
    {
        if (!Enum.IsDefined(material) || material is not (Material.Alloy or Material.Cells or Material.Ore or Material.Ice))
            return new(0, 0, 0, 0, 0, 0, collateral, false, "Choose a tradeable commodity.");
        if (!Valid(supplier) || !Valid(destination) || supplier == destination ||
            At(supplier).Port is not { Owner: Banner.Freehold, Integrity: > 0 } ||
            At(destination).Port is not { Owner: Banner.Freehold, Integrity: > 0 })
            return new(0, 0, 0, 0, 0, 0, collateral, false, "Repeat agreements require owned Freehold supplier and destination ports.");
        if (!FindLane(supplier, destination, Banner.Freehold, false, out _, out _))
            return new(0, 0, 0, 0, 0, 0, collateral, false, "No open route joins the agreement ports.");
        if (units is < 1 or > 24 || pricePerUnit is < 1 or > 250 || periods is < 1 or > 12 ||
            periodSeconds is < 20 or > 300 || graceSeconds is < 0 or > 120 || collateral is < 0 or > 500 ||
            minReserve is < 0 or > 100)
            return new(0, 0, 0, 0, 0, 0, collateral, false, "Choose 1–24 t, 1–250 cr/t, 1–12 periods, 20–300s period, 0–120s grace, collateral 0–500 and reserve 0–100.");
        if (priceCap > 0 && pricePerUnit > priceCap)
            return new(0, 0, 0, 0, 0, 0, collateral, false, $"Indexed price cap {priceCap} cr/t is below the signed {pricePerUnit} cr/t.");
        var reliable = P2SupplierReliability(supplier) >= 2;
        var supplierOwner = At(supplier).Port!.Owner;
        if (reliable && StandingWith(supplierOwner) <= StandingEmbargo)
            return new(0, 0, 0, 0, 0, 0, collateral, reliable, "Supplier standing is under embargo; first refusal is unavailable.");
        var perPeriod = units * pricePerUnit;
        return new(perPeriod, perPeriod * periods, Math.Max(0, perPeriod * (periods - 1)), periodSeconds * (long)TicksPerSecond,
            periods, Math.Max(1, perPeriod / 4), collateral, reliable, null);
    }

    public ActionResult P2SignRepeatAgreement(SectorId supplier, SectorId destination, Material material, int units,
        int pricePerUnit, int periods, int periodSeconds, int graceSeconds, int collateral = 0, int minReserve = 0,
        int priceCap = 0, int trancheBudget = 0)
    {
        var quote = P2QuoteRepeatAgreement(supplier, destination, material, units, pricePerUnit, periods, periodSeconds,
            graceSeconds, collateral, minReserve, priceCap);
        if (quote.Blocker is { } blocker) return ActionResult.Reject(blocker);
        if (State.P2RepeatAgreements is { Count: >= 16 }) return ActionResult.Reject("The repeat agreement register is full.");
        if (Credits < quote.PricePerPeriod) return ActionResult.Reject($"First repeat tranche needs {quote.PricePerPeriod:N0} cr.");
        var agreement = new P2RepeatAgreement
        {
            Id = P2NextId(), Sponsor = Banner.Freehold, Payer = Banner.Freehold, PayerAccount = "Freehold treasury",
            Supplier = supplier, Destination = destination, Origin = supplier, Material = material, TrancheUnits = units,
            PricePerUnit = pricePerUnit, PriceCap = priceCap, Indexed = priceCap > 0, Quality = "standard",
            FrequencyTicks = periodSeconds * (long)TicksPerSecond, GraceTicks = graceSeconds * (long)TicksPerSecond,
            PeriodsTotal = periods, PeriodsScheduled = 0, NextDueTick = State.Tick, MinimumReserve = minReserve,
            Collateral = collateral, TerminationPenalty = quote.TerminationPenalty,
            BudgetCap = trancheBudget > 0 ? trancheBudget : quote.TotalCommitment, QueueRepeats = true,
            Active = true, CreatedTick = State.Tick, Note = $"grace={graceSeconds}s;first_refusal={quote.FirstRefusal}"
        };
        (State.P2RepeatAgreements ??= []).Add(agreement);
        var tranche = P2BookRepeatTranche(agreement, State.Tick, out var bookBlocker);
        if (tranche is null)
        {
            agreement.Active = false;
            agreement.Note = $"Not booked: {bookBlocker}";
            return ActionResult.Reject(bookBlocker ?? "Could not book the first repeat tranche.");
        }
        EmitFact(SettlementFactKind.AgreementChanged, $"p2:repeat:{agreement.Id}", $"p2:repeat:{agreement.Id}:sign:{State.Tick}",
            actor: Banner.Freehold.ToString(), receiver: destination.Value.ToString(), beneficiary: Banner.Freehold,
            quantity: units, cost: quote.PricePerPeriod, origin: supplier, destination: destination, material: material,
            detail: $"periods={periods};period={periodSeconds}s;cap={priceCap};buffer={minReserve};collateral={collateral};first_refusal={quote.FirstRefusal}");
        return ActionResult.Accept($"Repeat agreement {agreement.Id}: {units} t {material} every {periodSeconds}s for " +
            $"{periods} periods at {pricePerUnit} cr/t; first tranche booked for {quote.PricePerPeriod:N0} cr; " +
            $"future exposure {quote.FutureExposure:N0} cr kept separate from real inbound inventory.");
    }

    private P2RepeatTranche? P2BookRepeatTranche(P2RepeatAgreement agreement, long dueTick, out string? blocker)
    {
        blocker = null;
        if (agreement.PeriodsScheduled >= agreement.PeriodsTotal) { blocker = "All periods are already scheduled."; return null; }
        if (agreement.PeriodsScheduled >= 1 && !agreement.QueueRepeats) { blocker = "Automatic queuing is off."; return null; }
        var price = agreement.Indexed && agreement.PriceCap > 0 ? Math.Min(agreement.PricePerUnit, agreement.PriceCap) : agreement.PricePerUnit;
        var cost = agreement.TrancheUnits * price;
        if (agreement.BudgetSpent + cost > agreement.BudgetCap)
        {
            blocker = $"Next tranche would exceed the agreement budget ({agreement.BudgetSpent + cost:N0} > {agreement.BudgetCap:N0} cr).";
            return null;
        }
        if (Credits < cost) { blocker = $"Tranche needs {cost:N0} cr but the treasury has {Credits:N0}."; return null; }
        Of(agreement.Payer).Credits = checked(Of(agreement.Payer).Credits - cost);
        var tranche = new P2RepeatTranche
        {
            Id = P2NextId(), AgreementId = agreement.Id, Period = agreement.PeriodsScheduled + 1,
            Supplier = agreement.Supplier, Destination = agreement.Destination, Material = agreement.Material,
            Units = agreement.TrancheUnits, UnitPrice = price, HeldCredits = cost, BookedTick = State.Tick,
            DeadlineTick = State.Tick + Math.Max(agreement.FrequencyTicks + agreement.GraceTicks, 60L * TicksPerSecond),
            Status = P2TrancheStatus.Booked, QueueRepeats = agreement.QueueRepeats,
            Note = $"booked period {agreement.PeriodsScheduled + 1} at {price} cr/t"
        };
        (State.P2RepeatTranches ??= []).Add(tranche);
        agreement.PeriodsScheduled++;
        agreement.NextDueTick = dueTick + agreement.FrequencyTicks;
        agreement.BudgetSpent += cost;
        RecordEconomy(EconomyEntryKind.FreightReservation, agreement.Destination, agreement.Payer,
            EconomyAccount.Faction, EconomyAccount.Escrow, cost);
        EmitFact(SettlementFactKind.AgreementChanged, $"p2:repeat:{agreement.Id}",
            $"p2:repeat:{agreement.Id}:tranche:{tranche.Id}:book:{State.Tick}",
            actor: Banner.Freehold.ToString(), receiver: agreement.Destination.Value.ToString(), beneficiary: agreement.Payer,
            quantity: tranche.Units, cost: cost, origin: agreement.Supplier, destination: agreement.Destination,
            material: agreement.Material, detail: $"period={tranche.Period};funded=true;future_exposure={Math.Max(0, agreement.PeriodsTotal - agreement.PeriodsScheduled) * agreement.TrancheUnits * price}");
        return tranche;
    }

    public ActionResult P2QueueRepeatTranche(int agreementId)
    {
        if (P2FindAgreement(agreementId) is not { Active: true } agreement)
            return ActionResult.Reject("Select an active repeat agreement.");
        if (State.Tick < agreement.NextDueTick) return ActionResult.Reject("The next tranche is not due yet.");
        var tranche = P2BookRepeatTranche(agreement, agreement.NextDueTick, out var blocker);
        if (tranche is null) return ActionResult.Reject(blocker ?? "The queued tranche could not be booked.");
        return ActionResult.Accept($"Queued repeat tranche {tranche.Id} for agreement {agreement.Id}: period {tranche.Period}, " +
            $"{tranche.Units} t at {tranche.UnitPrice} cr/t within budget.");
    }

    public ActionResult P2SetRepeatBudget(int agreementId, int totalBudget)
    {
        if (P2FindAgreement(agreementId) is not { Active: true } agreement)
            return ActionResult.Reject("Select an active repeat agreement.");
        if (totalBudget < agreement.BudgetSpent)
            return ActionResult.Reject($"Budget cannot fall below the {agreement.BudgetSpent:N0} cr already spent.");
        agreement.BudgetCap = totalBudget;
        agreement.Note = $"budget set to {totalBudget:N0} cr; queued repeats operating within budget";
        return ActionResult.Accept($"Agreement {agreement.Id} budget set to {totalBudget:N0} cr " +
            $"({totalBudget - agreement.BudgetSpent:N0} cr remaining).");
    }

    public ActionResult P2DeclineRepeatAgreement(int agreementId)
    {
        if (P2FindAgreement(agreementId) is not { } agreement) return ActionResult.Reject("Select a repeat agreement.");
        if (!agreement.Active) return ActionResult.Reject("That agreement is already closed.");
        var delivered = State.P2RepeatTranches?.Any(t => t.AgreementId == agreementId &&
            t.Status is P2TrancheStatus.Delivered or P2TrancheStatus.PartiallyFilled) == true;
        if (delivered) return ActionResult.Reject("Delivered or partially filled tranches must be settled or terminated, not declined.");
        var refund = 0;
        foreach (var tranche in State.P2RepeatTranches ?? [])
        {
            if (tranche.AgreementId != agreementId || tranche.Status is not (P2TrancheStatus.Booked or P2TrancheStatus.Interrupted)) continue;
            refund += tranche.HeldCredits;
            tranche.HeldCredits = 0;
            tranche.Status = P2TrancheStatus.Cancelled;
            tranche.ClosedTick = State.Tick;
            tranche.Note = "Declined before dispatch; escrow released.";
        }
        if (refund > 0)
        {
            Of(agreement.Payer).Credits = checked(Of(agreement.Payer).Credits + refund);
            RecordEconomy(EconomyEntryKind.FreightRelease, agreement.Destination, agreement.Payer,
                EconomyAccount.Escrow, EconomyAccount.Faction, refund);
        }
        agreement.Active = false;
        agreement.Declined = true;
        agreement.ClosedTick = State.Tick;
        agreement.Note = $"Declined before performance; {refund} cr released. No company stock was reserved or consumed.";
        return ActionResult.Accept($"Declined repeat agreement {agreement.Id}; {refund:N0} cr escrow returned and the " +
            $"company's own stock and frontier supply are unchanged.");
    }

    public ActionResult P2DispatchRepeatTranche(int trancheId, ShipId shipId)
    {
        if (P2FindTranche(trancheId) is not { } tranche) return ActionResult.Reject("Select a booked repeat tranche.");
        if (tranche.Status is P2TrancheStatus.Delivered or P2TrancheStatus.Cancelled)
            return ActionResult.Reject("That tranche is already closed.");
        if (P2FindAgreement(tranche.AgreementId) is not { Active: true })
            return ActionResult.Reject("The parent repeat agreement is not active.");
        if (Find(shipId) is not { Alive: true, Banner: Banner.Freehold } ship)
            return ActionResult.Reject("Select a living Freehold carrier.");
        if (ship.Freight is not null || ship.Shipment is not null || ship.Posting is not null || ship.Withdrawal is not null ||
            ship.TransitSeconds > 0)
            return ActionResult.Reject("The carrier already has another commitment or is in transit.");
        if (ship.Crew < ship.RequiredCrew) return ActionResult.Reject("Recruit the crew to operate this carrier.");
        var remaining = tranche.Units - tranche.UnitsFilled;
        if (remaining <= 0) return ActionResult.Reject("The tranche is already fully filled.");
        if (ship.Capacity - ship.Cargo.Total < remaining) return ActionResult.Reject($"Carrier needs {remaining} t free hold space.");
        if (!FindLane(ship.Sector, tranche.Supplier, Banner.Freehold, false, out _, out var pickup) ||
            !FindLane(tranche.Supplier, tranche.Destination, Banner.Freehold, false, out _, out var delivery))
            return ActionResult.Reject("No open lane reaches the supplier and destination.");
        if (ship.Id != State.Flagship && pickup + delivery > ship.Fuel)
            return ActionResult.Reject($"Route needs {pickup + delivery} fuel; carrier has {ship.Fuel}.");
        tranche.Carrier = ship.Id;
        tranche.LaneSource = tranche.Supplier;
        tranche.LaneDestination = tranche.Destination;
        tranche.Interrupted = false;
        tranche.Status = P2TrancheStatus.Dispatched;
        tranche.EtaTick = State.Tick + (long)Math.Max(1, pickup + delivery) * Math.Max(4, LaneTravelSeconds(ship)) * TicksPerSecond;
        tranche.Note = $"dispatched on {ship.Name} from {Spec(tranche.Supplier).Name} to {Spec(tranche.Destination).Name}";
        return ActionResult.Accept($"Tranche {tranche.Id} dispatched on {ship.Name}: {remaining} t {tranche.Material}, " +
            $"arrival in {Math.Max(0, (tranche.EtaTick - State.Tick) / TicksPerSecond)}s.");
    }

    public ActionResult P2InterruptLane(SectorId source, SectorId destination)
    {
        var count = 0;
        foreach (var tranche in State.P2RepeatTranches ?? [])
        {
            if (tranche.Status != P2TrancheStatus.Dispatched) continue;
            if (tranche.LaneSource != source || tranche.LaneDestination != destination) continue;
            tranche.Status = P2TrancheStatus.Interrupted;
            tranche.Interrupted = true;
            tranche.EtaTick = 0;
            tranche.Note = "Lane interrupted; parent agreement remains independent of carrier; assign a replacement carrier or substitute source.";
            count++;
        }
        if (count == 0) return ActionResult.Reject("No dispatched repeat tranche is using that lane.");
        EmitFact(SettlementFactKind.AgreementChanged, $"p2:lane-interrupt:{source.Value}:{destination.Value}",
            $"p2:lane-interrupt:{source.Value}:{destination.Value}:{State.Tick}",
            actor: Banner.Freehold.ToString(), receiver: destination.Value.ToString(), beneficiary: Banner.Freehold,
            quantity: count, origin: source, destination: destination, detail: "repeat_lane=interrupted");
        return ActionResult.Accept($"Interrupted {count} dispatched repeat tranche(s) on " +
            $"{Spec(source).Name}->{Spec(destination).Name}; escrow retained and resumable.");
    }

    public ActionResult P2AssignReplacementCarrier(int trancheId, ShipId shipId)
    {
        if (P2FindTranche(trancheId) is not { } tranche) return ActionResult.Reject("Select a repeat tranche.");
        if (tranche.Status is not (P2TrancheStatus.Interrupted or P2TrancheStatus.Booked or P2TrancheStatus.PartiallyFilled))
            return ActionResult.Reject("Only an interrupted or partially filled tranche can take a replacement carrier.");
        if (P2FindAgreement(tranche.AgreementId) is not { Active: true })
            return ActionResult.Reject("The parent repeat agreement is not active.");
        if (Find(shipId) is not { Alive: true, Banner: Banner.Freehold } ship)
            return ActionResult.Reject("Select a living Freehold replacement carrier.");
        if (ship.Freight is not null || ship.Shipment is not null || ship.Posting is not null || ship.Withdrawal is not null ||
            ship.TransitSeconds > 0)
            return ActionResult.Reject("The replacement carrier already has another commitment.");
        if (ship.Crew < ship.RequiredCrew) return ActionResult.Reject("Recruit the crew to operate this carrier.");
        var remaining = tranche.Units - tranche.UnitsFilled;
        if (ship.Capacity - ship.Cargo.Total < remaining) return ActionResult.Reject($"Carrier needs {remaining} t free hold space.");
        if (!FindLane(ship.Sector, tranche.Supplier, Banner.Freehold, false, out _, out var pickup) ||
            !FindLane(tranche.Supplier, tranche.Destination, Banner.Freehold, false, out _, out var delivery))
            return ActionResult.Reject("Replacement carrier has no open route through the supplier and destination.");
        if (ship.Id != State.Flagship && pickup + delivery > ship.Fuel)
            return ActionResult.Reject($"Replacement route needs {pickup + delivery} fuel; carrier has {ship.Fuel}.");
        tranche.Carrier = ship.Id;
        tranche.LaneSource = tranche.Supplier;
        tranche.LaneDestination = tranche.Destination;
        tranche.Interrupted = false;
        tranche.Status = P2TrancheStatus.Dispatched;
        tranche.EtaTick = State.Tick + (long)Math.Max(1, pickup + delivery) * Math.Max(4, LaneTravelSeconds(ship)) * TicksPerSecond;
        tranche.Note = $"replacement carrier {ship.Name} assigned; parent agreement {tranche.AgreementId} independent of the previous hull";
        EmitFact(SettlementFactKind.AgreementChanged, $"p2:repeat:{tranche.AgreementId}",
            $"p2:repeat:{tranche.AgreementId}:replace-carrier:{tranche.Id}:{State.Tick}",
            actor: Banner.Freehold.ToString(), receiver: tranche.Destination.Value.ToString(), beneficiary: Banner.Freehold,
            quantity: remaining, ship: ship.Id, origin: tranche.Supplier, destination: tranche.Destination,
            material: tranche.Material, detail: "replacement_carrier=assigned");
        return ActionResult.Accept($"Replacement carrier {ship.Name} assigned to tranche {tranche.Id}; " +
            $"remaining {remaining} t {tranche.Material} will arrive in {Math.Max(0, (tranche.EtaTick - State.Tick) / TicksPerSecond)}s.");
    }

    public ActionResult P2AssignSubstituteSource(int trancheId, SectorId source)
    {
        if (P2FindTranche(trancheId) is not { } tranche) return ActionResult.Reject("Select a repeat tranche.");
        if (tranche.Status is P2TrancheStatus.Delivered or P2TrancheStatus.Cancelled)
            return ActionResult.Reject("That tranche is already closed.");
        if (!Valid(source) || source == tranche.Destination || At(source).Port is not { } port ||
            !Accessible(Banner.Freehold, source))
            return ActionResult.Reject("Substitute source must be an accessible port distinct from the destination.");
        if (!FindLane(source, tranche.Destination, Banner.Freehold, false, out _, out _))
            return ActionResult.Reject("No open route from the substitute source to the destination.");
        if (P2FindAgreement(tranche.AgreementId) is not { Active: true })
            return ActionResult.Reject("The parent repeat agreement is not active.");
        tranche.Supplier = source;
        tranche.Interrupted = true;
        if (tranche.Status == P2TrancheStatus.Dispatched) tranche.Status = P2TrancheStatus.Interrupted;
        tranche.EtaTick = 0;
        tranche.LaneSource = null;
        tranche.LaneDestination = null;
        tranche.Note = $"substitute source {Spec(source).Name} at the signed {tranche.UnitPrice} cr/t; reassign carrier to resume.";
        return ActionResult.Accept($"Tranche {tranche.Id} switched to substitute source {Spec(source).Name} " +
            $"at signed {tranche.UnitPrice} cr/t; assign a carrier to resume.");
    }

    public ActionResult P2DeliverTrancheByShipment(int trancheId, string shipmentKey)
    {
        if (string.IsNullOrWhiteSpace(shipmentKey)) return ActionResult.Reject("Name the shipment settling this tranche.");
        if (P2FindTranche(trancheId) is not { } tranche) return ActionResult.Reject("Select a repeat tranche.");
        if (tranche.Status is P2TrancheStatus.Delivered or P2TrancheStatus.Cancelled)
            return ActionResult.Reject("That tranche is already closed.");
        var used = State.P2UsedShipments ??= [];
        if (used.ContainsKey(shipmentKey))
            return ActionResult.Reject($"Shipment {shipmentKey} already settled tranche {used[shipmentKey]}; one shipment cannot pay two tranches.");
        var remaining = tranche.Units - tranche.UnitsFilled;
        if (remaining <= 0) return ActionResult.Reject("That tranche is already full.");
        if (At(tranche.Supplier).Port is not { } source || At(tranche.Destination).Port is not { Owner: Banner.Freehold } destination)
            return ActionResult.Reject("Supplier or destination port is unavailable.");
        var stock = source.Owner == Banner.Freehold ? source.Stock[tranche.Material] : source.MarketStock[tranche.Material];
        var room = AvailableCapacity(tranche.Destination, false);
        var take = Math.Min(remaining, Math.Min(stock, room));
        if (take <= 0) return ActionResult.Reject("Supplier stock or destination depot room is unavailable.");
        if (source.Owner == Banner.Freehold)
        {
            source.Stock = source.Stock.Add(tranche.Material, -take);
            RecordStockFlow(source, tranche.Material, StockPool.Depot, -take);
        }
        else
        {
            source.MarketStock = source.MarketStock.Add(tranche.Material, -take);
            RecordStockFlow(source, tranche.Material, StockPool.Exchange, -take);
        }
        destination.Stock = destination.Stock.Add(tranche.Material, take);
        RecordStockFlow(destination, tranche.Material, StockPool.Depot, take);
        var cost = Math.Min(tranche.HeldCredits, take * tranche.UnitPrice);
        tranche.HeldCredits -= cost;
        source.Funds = checked(source.Funds + cost);
        RecordEconomy(EconomyEntryKind.FreightDelivery, tranche.Destination, Banner.Freehold, EconomyAccount.Escrow,
            EconomyAccount.Exchange, cost, material: tranche.Material, units: take);
        tranche.UnitsFilled += take;
        tranche.ShipmentKey = shipmentKey;
        used[shipmentKey] = tranche.Id;
        if (tranche.UnitsFilled >= tranche.Units)
        {
            tranche.Status = P2TrancheStatus.Delivered;
            tranche.ClosedTick = State.Tick;
            tranche.Note = $"settled {tranche.Units}/{tranche.Units} at signed {tranche.UnitPrice} cr/t via {shipmentKey}";
            P2SupplierDelivered(tranche.Supplier, tranche.AgreementId);
        }
        else
        {
            tranche.Status = P2TrancheStatus.PartiallyFilled;
            tranche.Note = $"partially filled {tranche.UnitsFilled}/{tranche.Units}; {tranche.HeldCredits} cr remains escrowed";
        }
        EmitFact(SettlementFactKind.FreightDelivered, $"p2:repeat:{tranche.AgreementId}",
            $"p2:repeat:{tranche.Id}:shipment:{shipmentKey}:{State.Tick}",
            actor: Banner.Freehold.ToString(), receiver: tranche.Destination.Value.ToString(), beneficiary: Banner.Freehold,
            quantity: take, cost: cost, ship: tranche.Carrier, origin: tranche.Supplier, destination: tranche.Destination,
            material: tranche.Material, detail: $"agreement={tranche.AgreementId};period={tranche.Period};shipment={shipmentKey};price={tranche.UnitPrice}");
        P2CompleteAgreementIfDone(tranche.AgreementId);
        return ActionResult.Accept($"Shipment {shipmentKey} delivered {take} t {tranche.Material} for tranche {tranche.Id} " +
            $"at signed {tranche.UnitPrice} cr/t; {tranche.HeldCredits} cr remains escrowed for the unfilled balance.");
    }

    private void P2SupplierDelivered(SectorId supplier, int agreementId)
    {
        var stats = State.P2SupplierDeliveries ??= [];
        stats[supplier.Value] = stats.GetValueOrDefault(supplier.Value) + 1;
        if (P2FindAgreement(agreementId) is { } agreement)
            agreement.Note = $"{agreement.Note}; delivery #{stats[supplier.Value]} settled at {State.Tick}";
    }

    private void P2CompleteAgreementIfDone(int agreementId)
    {
        if (P2FindAgreement(agreementId) is not { } agreement) return;
        if (agreement.PeriodsScheduled < agreement.PeriodsTotal) return;
        if (State.P2RepeatTranches?.Any(t => t.AgreementId == agreementId &&
            t.Status is not (P2TrancheStatus.Delivered or P2TrancheStatus.Cancelled)) == true) return;
        agreement.Active = false;
        agreement.ClosedTick = State.Tick;
        agreement.Note = $"{agreement.Note}; all {agreement.PeriodsTotal} periods settled";
    }

    public ActionResult P2TerminateRepeatAgreement(int agreementId, string reason = "terminated")
    {
        if (P2FindAgreement(agreementId) is not { } agreement) return ActionResult.Reject("Select a repeat agreement.");
        if (!agreement.Active) return ActionResult.Reject("That agreement is already closed.");
        var penalty = agreement.TerminationPenalty;
        if (Credits < penalty)
            return ActionResult.Reject($"Termination penalty needs {penalty:N0} cr.");
        if (penalty > 0)
        {
            Of(agreement.Payer).Credits = checked(Of(agreement.Payer).Credits - penalty);
            if (At(agreement.Supplier).Port is { } supplier) supplier.Funds = checked(supplier.Funds + penalty);
            RecordEconomy(EconomyEntryKind.FeederTransfer, agreement.Destination, Banner.Freehold,
                EconomyAccount.Faction, EconomyAccount.Exchange, penalty);
        }
        var refund = 0;
        var kept = 0;
        foreach (var tranche in State.P2RepeatTranches ?? [])
        {
            if (tranche.AgreementId != agreementId) continue;
            if (tranche.Status is P2TrancheStatus.Booked or P2TrancheStatus.Interrupted)
            {
                refund += tranche.HeldCredits;
                tranche.HeldCredits = 0;
                tranche.Status = P2TrancheStatus.Cancelled;
                tranche.ClosedTick = State.Tick;
                tranche.Note = "Cancelled by agreement termination; escrow refunded.";
            }
            else if (tranche.Status is P2TrancheStatus.Dispatched or P2TrancheStatus.PartiallyFilled)
                kept++;
        }
        if (refund > 0)
        {
            Of(agreement.Payer).Credits = checked(Of(agreement.Payer).Credits + refund);
            RecordEconomy(EconomyEntryKind.FreightRelease, agreement.Destination, agreement.Payer,
                EconomyAccount.Escrow, EconomyAccount.Faction, refund);
        }
        agreement.Active = false;
        agreement.ClosedTick = State.Tick;
        agreement.Note = $"{reason}: penalty {penalty} cr settled to supplier; {refund} cr uncommitted escrow returned; " +
            $"{kept} dispatched tranche(s) retain funded obligations";
        EmitFact(SettlementFactKind.AgreementChanged, $"p2:repeat:{agreement.Id}",
            $"p2:repeat:{agreement.Id}:terminate:{State.Tick}", actor: Banner.Freehold.ToString(),
            receiver: agreement.Supplier.Value.ToString(), beneficiary: Banner.Freehold,
            quantity: agreement.PeriodsTotal - agreement.PeriodsScheduled, cost: penalty,
            origin: agreement.Supplier, destination: agreement.Destination, material: agreement.Material,
            detail: $"penalty={penalty};refund={refund};inflight={kept};future=0");
        return ActionResult.Accept($"Repeat agreement {agreement.Id} terminated: penalty {penalty:N0} cr paid, " +
            $"{refund:N0} cr uncommitted escrow returned, {kept} dispatched tranche(s) keep their funded obligation, " +
            $"future unbooked exposure is now 0 cr.");
    }

    public P2RenewalQuote P2QuoteRepeatRenewal(int agreementId)
    {
        if (P2FindAgreement(agreementId) is not { } agreement)
            return new(false, 0, 0, 0, "Select a repeat agreement.");
        var deliveries = P2SupplierReliability(agreement.Origin);
        var owner = At(agreement.Origin).Port?.Owner ?? Banner.Meridian;
        var standing = StandingWith(owner);
        var firstRefusal = deliveries >= 2 && standing > StandingEmbargo;
        string? blocker = standing <= StandingEmbargo ? "Supplier standing is under embargo; first refusal is unavailable." :
            deliveries < 2 ? $"Supplier has {deliveries} completed repeat deliveries; first refusal needs 2." : null;
        return new(firstRefusal, standing, agreement.PricePerUnit, deliveries, blocker);
    }

    private string P2AgreementDisruption(P2RepeatAgreement agreement)
    {
        var conflicts = new List<string>();
        foreach (var id in new[] { agreement.Destination, agreement.Origin }.Distinct())
        {
            if (At(id).Port is not { } port) continue;
            if (agreement.Material == Material.Cells && port.Has(Facility.Relay) && port.SupplySeconds <= 6)
                conflicts.Add($"relay burn at {Spec(id).Name}");
            if (port.Build is { } build && build.Materials[agreement.Material] > port.Stock[agreement.Material] + build.StagedInputs[agreement.Material])
                conflicts.Add($"yard input competition at {Spec(id).Name}");
        }
        var laneLoss = State.RouteObservations?.Any(o => o.Source == agreement.Supplier && o.Destination == agreement.Destination && o.Outcome == "loss") == true;
        var pendingEscort = State.EscortRequests?.Any(r => r.Source == agreement.Supplier && r.Destination == agreement.Destination && !r.Fulfilled) == true;
        if (laneLoss || pendingEscort) conflicts.Add("escort coverage needed on the lane");
        return conflicts.Count == 0 ? "no conflicts with relay burn, escorts or yard inputs" : string.Join("; ", conflicts);
    }

    public IReadOnlyList<string> P2RepeatCalendar()
    {
        var rows = new List<string>();
        foreach (var agreement in State.P2RepeatAgreements ?? [])
        {
            if (!agreement.Active) continue;
            var remaining = Math.Max(0, agreement.PeriodsTotal - agreement.PeriodsScheduled);
            var price = agreement.Indexed && agreement.PriceCap > 0 ? Math.Min(agreement.PricePerUnit, agreement.PriceCap) : agreement.PricePerUnit;
            var nextDue = (int)Math.Max(0, (agreement.NextDueTick - State.Tick) / TicksPerSecond);
            var capacity = At(agreement.Destination).Port is { } dest
                ? $"depot room {Math.Max(0, dest.WarehouseCapacity - dest.Stock.Total - ReservedCapacity(agreement.Destination, false))} t" : "no depot";
            rows.Add($"#{agreement.Id} {Spec(agreement.Supplier).Name}->{Spec(agreement.Destination).Name} " +
                $"{agreement.TrancheUnits} t {agreement.Material} @ {price} cr/t · next {nextDue}s · " +
                $"{remaining} queued · {(long)remaining * agreement.TrancheUnits * price:N0} cr future exposure · " +
                $"budget {agreement.BudgetCap - agreement.BudgetSpent:N0}/{agreement.BudgetCap:N0} cr · {capacity} · " +
                $"queue={(agreement.QueueRepeats ? "on" : "off")} · conflicts: {P2AgreementDisruption(agreement)}");
        }
        foreach (var tranche in State.P2RepeatTranches ?? [])
        {
            if (tranche.Status is P2TrancheStatus.Delivered or P2TrancheStatus.Cancelled) continue;
            var eta = tranche.Status == P2TrancheStatus.Dispatched && tranche.EtaTick > State.Tick
                ? $"{((tranche.EtaTick - State.Tick) / TicksPerSecond)}s" : "queued";
            rows.Add($"  tranche #{tranche.Id} agreement #{tranche.AgreementId} period {tranche.Period} " +
                $"{tranche.Units - tranche.UnitsFilled}/{tranche.Units} t {tranche.Material} · {tranche.Status} · eta {eta} · " +
                $"escrow {tranche.HeldCredits} cr");
        }
        return rows;
    }

    private void StepP2RepeatAgreements()
    {
        if (State.P2RepeatAgreements is { Count: > 0 } agreements)
        {
            foreach (var agreement in agreements)
            {
                if (!agreement.Active) continue;
                P2CompleteAgreementIfDone(agreement.Id);
                if (!agreement.Active || !agreement.QueueRepeats) continue;
                if (agreement.PeriodsScheduled >= agreement.PeriodsTotal) continue;
                if (State.Tick < agreement.NextDueTick) continue;
                var booked = P2BookRepeatTranche(agreement, agreement.NextDueTick, out var blocker);
                if (booked is null) agreement.Note = $"{blocker} (queued, not breached)";
            }
        }
        if (State.P2RepeatTranches is { Count: > 0 } tranches)
        {
            foreach (var tranche in tranches)
            {
                if (tranche.Status != P2TrancheStatus.Dispatched || tranche.Interrupted) continue;
                if (State.Tick < tranche.EtaTick) continue;
                if (At(tranche.Supplier).Port is not { } source ||
                    At(tranche.Destination).Port is not { Owner: Banner.Freehold } destination)
                {
                    tranche.Status = P2TrancheStatus.Interrupted;
                    tranche.Interrupted = true;
                    tranche.Note = "Supplier or destination port lost mid-route; assign a substitute source or carrier.";
                    continue;
                }
                var remaining = tranche.Units - tranche.UnitsFilled;
                var stock = source.Owner == Banner.Freehold ? source.Stock[tranche.Material] : source.MarketStock[tranche.Material];
                var room = AvailableCapacity(tranche.Destination, false);
                var take = Math.Min(remaining, Math.Min(stock, room));
                if (take <= 0)
                {
                    if (State.Tick > tranche.DeadlineTick)
                    {
                        tranche.Status = P2TrancheStatus.Interrupted;
                        tranche.Interrupted = true;
                        tranche.Note = "Tranche missed its delivery window; escrow retained for renegotiation or breach settlement.";
                    }
                    continue;
                }
                if (source.Owner == Banner.Freehold)
                {
                    source.Stock = source.Stock.Add(tranche.Material, -take);
                    RecordStockFlow(source, tranche.Material, StockPool.Depot, -take);
                }
                else
                {
                    source.MarketStock = source.MarketStock.Add(tranche.Material, -take);
                    RecordStockFlow(source, tranche.Material, StockPool.Exchange, -take);
                }
                destination.Stock = destination.Stock.Add(tranche.Material, take);
                RecordStockFlow(destination, tranche.Material, StockPool.Depot, take);
                var cost = Math.Min(tranche.HeldCredits, take * tranche.UnitPrice);
                tranche.HeldCredits -= cost;
                source.Funds = checked(source.Funds + cost);
                RecordEconomy(EconomyEntryKind.FreightDelivery, tranche.Destination, Banner.Freehold,
                    EconomyAccount.Escrow, EconomyAccount.Exchange, cost, material: tranche.Material, units: take);
                tranche.UnitsFilled += take;
                if (tranche.UnitsFilled >= tranche.Units)
                {
                    tranche.Status = P2TrancheStatus.Delivered;
                    tranche.ClosedTick = State.Tick;
                    tranche.Note = $"settled {tranche.Units}/{tranche.Units} at signed {tranche.UnitPrice} cr/t";
                    P2SupplierDelivered(tranche.Supplier, tranche.AgreementId);
                }
                else
                {
                    tranche.Status = P2TrancheStatus.PartiallyFilled;
                    tranche.Note = $"partially filled {tranche.UnitsFilled}/{tranche.Units}; supplier short; escrow retained";
                }
                EmitFact(SettlementFactKind.FreightDelivered, $"p2:repeat:{tranche.AgreementId}",
                    $"p2:repeat:{tranche.Id}:auto:{State.Tick}",
                    actor: tranche.Carrier?.Value.ToString() ?? Banner.Freehold.ToString(),
                    receiver: tranche.Destination.Value.ToString(), beneficiary: Banner.Freehold,
                    quantity: take, cost: cost, ship: tranche.Carrier, origin: tranche.Supplier,
                    destination: tranche.Destination, material: tranche.Material,
                    detail: $"agreement={tranche.AgreementId};period={tranche.Period};price={tranche.UnitPrice};partial={tranche.UnitsFilled < tranche.Units}");
                P2CompleteAgreementIfDone(tranche.AgreementId);
            }
        }
    }

}

// ---------- 2E: saleable observation reports ----------

public enum P2ReportKind
{
    GeologicalDeposit, CommercialShortage, CompetingShipments, MilitaryRecon, AssaultWarning,
    IndustrialProduction, PoliticalExpansion, WarForecast, NavigationHazard, PirateMonitoring, MissingVessel
}

public sealed class P2Report
{
    public int Id { get; set; }
    public string Author { get; set; } = "Freehold survey office";
    public string Method { get; set; } = "relay";
    public long Tick { get; set; }
    public long ObservedTick { get; set; }
    public P2ReportKind Kind { get; set; }
    public SectorId Sector { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public SectorId? RelatedSector { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public Material? Material { get; set; }
    public string ObservedValue { get; set; } = "";
    public string InferredValue { get; set; } = "";
    public bool Observed { get; set; }
    public bool Inferred { get; set; }
    public int Confidence { get; set; }
    public int Uncertainty { get; set; }
    public int Version { get; set; }
    public long FreshnessTicks { get; set; }
    public bool Exclusive { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public Banner? ExclusiveBuyer { get; set; }
    public List<int> PermittedBuyers { get; set; } = [];
    public List<int> SoldBuyers { get; set; } = [];
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<int>? ActedBuyers { get; set; }
    public string Subject { get; set; } = "";
    public int BasePrice { get; set; }
    public bool SiteRight { get; set; }
    public string RightsBasis { get; set; } = "Freehold jurisdiction";
}

public readonly record struct P2ReportSaleQuote(int Id, int Price, int AgeSeconds, int Uncertainty, bool Fresh, string? Blocker);

public sealed partial class CampaignState
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<P2Report>? P2Reports { get; set; }
}

public sealed partial class Campaign
{
    public const int P2ReportFreshnessSeconds = 120;
    public const int P2ReportLastKnownSeconds = 30;

    private enum P2ObservationChainIssue { None, Disconnected, Stale }

    private P2ObservationChainIssue P2ObservationChainIssueFor(SectorId sector, RelayReading reading)
    {
        if (reading.Source == RelayObservation.None && Flagship.Sector != sector && !TryGetScoutReport(sector, out _))
            return P2ObservationChainIssue.Disconnected;
        if (reading.Source == RelayObservation.LastKnown &&
            State.Tick - (reading.ObservedAt ?? State.Tick) > P2ReportLastKnownSeconds * TicksPerSecond)
            return P2ObservationChainIssue.Stale;
        return P2ObservationChainIssue.None;
    }

    public IReadOnlyList<P2Report> P2Reports => State.P2Reports ?? (IReadOnlyList<P2Report>)[];

    public P2Report? P2FindReport(int id) => State.P2Reports?.Find(r => r.Id == id);

    private string? P2ReportAuthorization(P2ReportKind kind, SectorId sector, out string basis)
    {
        basis = "Freehold jurisdiction";
        if (!Valid(sector) || !Charted(sector)) return "Select a charted sector with an available observation.";
        var sectorState = At(sector);
        var site = State.DiscoverySites?.Where(s => s.Sector == sector).OrderBy(s => s.Id).ToList() ?? [];
        var freeholdSite = site.Any(s => (s.Status is DiscoveryStatus.Verified or DiscoveryStatus.Reserved or DiscoveryStatus.Exhausted or DiscoveryStatus.Transferred) &&
            (s.Discoverer == Banner.Freehold || s.RightsOwner == Banner.Freehold));
        if (sectorState.Port is null || sectorState.Port.Owner == Banner.Freehold || sectorState.Controller == Banner.Freehold ||
            Flagship.Sector == sector)
        {
            if (freeholdSite) basis = "Freehold site rights and jurisdiction";
            return null;
        }
        var owner = sectorState.Port.Owner;
        if (Between(Banner.Freehold, owner) == Relation.War)
            return "Sector jurisdiction is at war; no observation sales are authorized.";
        var treaty = State.Treaties?.FirstOrDefault(t => t.Active && !t.Breached && t.Counterparty == owner &&
            State.Tick < t.EndTick && t.Kind is TreatyKind.Access or TreatyKind.TradeQuota);
        if (treaty is not null)
        {
            basis = $"Treaty {treaty.Id} ({treaty.Kind}) with {Catalog.Faction(owner).Name}";
            return null;
        }
        if (freeholdSite)
        {
            basis = "Freehold site rights in foreign jurisdiction";
            return null;
        }
        if (site.Any(s => s.RightsOwner is { } rights && rights != Banner.Freehold && s.Status != DiscoveryStatus.Reported))
            return "Site rights belong to another party; sale of those observations is refused.";
        return "No site right or treaty grants authorization to sell observations here.";
    }

    private (string Observed, string Inferred, int BasePrice, bool Forecast) P2ReportObservation(P2ReportKind kind, SectorId sector, Material material)
    {
        var s = At(sector);
        switch (kind)
        {
            case P2ReportKind.GeologicalDeposit:
                var tons = P2DepositValue(s);
                var deep = s.Deposit is { } tap ? Math.Max(0, tap.Stored + tap.Remaining) : 0;
                return ($"{tons} grade-tons surface; {deep} t deep deposit at {Spec(sector).Name}",
                    $"estimated recoverable {tons * 3 / 5} t with current extraction skill", 70, false);
            case P2ReportKind.CommercialShortage:
                var forecast = ForecastSupply(sector, material, StockPool.Depot);
                return ($"depot {s.Port?.Stock[material] ?? 0} t {material}, inbound {forecast.Inbound} t",
                    $"inferred shortfall {forecast.Shortfall} t, condition {forecast.Condition}", 80, true);
            case P2ReportKind.CompetingShipments:
                var competing = State.Ships.Count(sh => sh.Alive &&
                    ((sh.Freight is { } f && f.Terms.Destination == sector && f.Terms.Material == material) ||
                     (sh.Shipment is { } ship && ship.Destination == sector && ship.Material == material)));
                return ($"{competing} active shipments of {material} are bound for {Spec(sector).Name}",
                    $"inferred arrival competition in the next window ({competing} lots)", 75, true);
            case P2ReportKind.MilitaryRecon:
                var foreignHulls = State.Ships.Count(sh => sh.Alive && sh.Sector == sector && sh.Banner != Banner.Freehold);
                var hostileHulls = State.Ships.Count(sh => sh.Alive && sh.Sector == sector && Hostile(sh.Banner, Banner.Freehold));
                return ($"{foreignHulls} foreign hull(s), {hostileHulls} hostile at {Spec(sector).Name}",
                    $"inferred combat readiness from {foreignHulls} observed hulls", 65, true);
            case P2ReportKind.AssaultWarning:
                var raiders = (State.RaiderFleets ?? []).Count(f => f.Position == sector);
                var assault = State.Ships.Count(sh => sh.Alive && sh.Sector == sector && sh.Order.Duty == Duty.Assault);
                return ($"{raiders} raider flotilla(s), {assault} assault-order hull(s) observed at {Spec(sector).Name}",
                    $"inferred assault warning credibility {(raiders + assault > 0 ? "credible" : "low")}", 90, true);
            case P2ReportKind.IndustrialProduction:
                var build = s.Port?.Build;
                return ($"yard {build?.Hull.ToString() ?? "idle"} work {build?.Work ?? 0}/{build?.WorkTarget ?? 0}; " +
                    $"cycles {s.Port?.IndustrialCycles ?? 0}; integrity {s.Port?.Integrity ?? 0}",
                    $"inferred production rate {s.Port?.IndustrialCycles ?? 0} cycles per shift", 55, true);
            case P2ReportKind.PoliticalExpansion:
                var controller = s.Controller ?? s.Port?.Owner;
                var expansion = controller is { } cb ? Of(cb).Expansion : 0;
                return ($"controller {controller?.ToString() ?? "none"}; expansion score {expansion} at {Spec(sector).Name}",
                    $"inferred political expansion pressure {(expansion > 0 ? "rising" : "flat")}", 60, true);
            case P2ReportKind.WarForecast:
                var wars = 0;
                foreach (var a in Catalog.Banners)
                foreach (var b in Catalog.Banners)
                    if (a < b && a != Banner.Freehold && b != Banner.Freehold && Between(a, b) == Relation.War) wars++;
                var exhausted = State.Strategic?.WarExhaustion?.Max() ?? 0;
                return ($"{wars} active war pair(s) among foreign houses; max war exhaustion {exhausted}",
                    $"inferred war forecast: {(wars > 0 ? "escalation remains credible" : "de-escalation")}", 85, true);
            case P2ReportKind.NavigationHazard:
                var laneObs = State.RouteObservations?.Where(o => o.Source == sector || o.Destination == sector).ToList() ?? [];
                var losses = laneObs.Count(o => o.Outcome == "loss");
                var late = laneObs.Count(o => o.Outcome == "late");
                var blocked = laneObs.Count(o => o.Outcome == "blocked");
                return ($"{laneObs.Count} observed traversals touching {Spec(sector).Name}: {losses} loss, {late} late, {blocked} blocked",
                    $"inferred navigation hazard {(losses + late + blocked > 0 ? "elevated" : "nominal")}", 70, true);
            case P2ReportKind.PirateMonitoring:
                var raiderPositions = (State.RaiderFleets ?? []).Count(f => f.Position == sector);
                var routeLosses = State.RouteObservations?.Count(o => (o.Source == sector || o.Destination == sector) && o.Outcome == "loss") ?? 0;
                return ($"{raiderPositions} raider flotilla(s) at {Spec(sector).Name}; {routeLosses} lane losses observed",
                    $"inferred pirate risk {(raiderPositions + routeLosses > 0 ? "elevated" : "low")}", 80, true);
            case P2ReportKind.MissingVessel:
                var lossesCount = Of(Banner.Freehold).Losses;
                var receipts = State.Ships.Count(sh => sh.LastFreight is { Outcome: not FreightOutcome.Delivered } ||
                    sh.Freight is { } && sh.TransitSeconds > 0);
                return ($"{lossesCount} Freehold hull loss episode(s); {receipts} overdue or in-transit manifests observed",
                    $"inferred missing-vessel search area around {Spec(sector).Name}", 75, true);
            default:
                return ("No observation", "No inference", 40, false);
        }
    }

    public ActionResult P2PublishReport(P2ReportKind kind, SectorId sector, Material? material = null,
        bool exclusive = false, Banner? buyer = null)
    {
        if (!Enum.IsDefined(kind)) return ActionResult.Reject("Choose a valid report family.");
        if (!Valid(sector) || !Charted(sector)) return ActionResult.Reject("Select a charted sector to observe.");
        var usedMaterial = material ?? Material.Cells;
        if (!Enum.IsDefined(usedMaterial)) return ActionResult.Reject("Choose a valid material for this report.");
        var blocker = P2ReportAuthorization(kind, sector, out var basis);
        if (blocker is not null) return ActionResult.Reject(blocker);
        var telemetry = new RelayTelemetry();
        telemetry.Refresh(this);
        var reading = telemetry.Read(sector);
        var observed = reading.Observed || Flagship.Sector == sector || TryGetScoutReport(sector, out _);
        if (!observed)
            return ActionResult.Reject("No observation of that sector is available to the seller; disconnected sensors cannot be sold.");
        var chainIssue = P2ObservationChainIssueFor(sector, reading);
        if (chainIssue == P2ObservationChainIssue.Disconnected)
            return ActionResult.Reject("The observation chain is disconnected and the report cannot be refreshed.");
        if (chainIssue == P2ObservationChainIssue.Stale)
            return ActionResult.Reject("The last-known reading is stale beyond the connected window; refresh via relay, scout or probe.");
        if (exclusive && (buyer is not { } only || only == Banner.Freehold || !Enum.IsDefined(only)))
            return ActionResult.Reject("Exclusive sale needs a named foreign buyer.");
        var obs = P2ReportObservation(kind, sector, usedMaterial);
        var keyMaterial = kind is P2ReportKind.GeologicalDeposit or P2ReportKind.CommercialShortage or P2ReportKind.CompetingShipments
            ? usedMaterial : (Material?)null;
        var existing = (State.P2Reports ?? []).Where(r => r.Kind == kind && r.Sector == sector && r.Material == keyMaterial)
            .OrderByDescending(r => r.Version).FirstOrDefault();
        var observedTick = reading.ObservedAt ?? State.Tick;
        if (existing is not null && existing.Tick == State.Tick && existing.ObservedValue == obs.Observed)
            return ActionResult.Reject($"Duplicate version refused: report {existing.Id} v{existing.Version} already covers this unchanged observation.");
        var version = (existing?.Version ?? 0) + 1;
        var confidence = Math.Max(10, reading.Confidence);
        var live = reading.Live || Flagship.Sector == sector || reading.Source == RelayObservation.Scout;
        var uncertainty = Math.Clamp(100 - confidence + (live ? 0 : 10), 0, 100);
        var sight = State.DiscoverySites?.Any(s => s.Sector == sector && s.RightsOwner == Banner.Freehold) == true;
        var permitted = exclusive ? new List<int> { (int)buyer!.Value } :
            Catalog.Banners.Where(b => b != Banner.Freehold && Between(Banner.Freehold, b) != Relation.War)
                .Select(b => (int)b).ToList();
        if (permitted.Count == 0) return ActionResult.Reject("No permitted buyer is at peace with the Freehold.");
        var report = new P2Report
        {
            Id = P2NextId(), Author = "Freehold survey office", Method = live ? reading.Source.ToString().ToLowerInvariant() : "scout",
            Tick = State.Tick, ObservedTick = observedTick, Kind = kind, Sector = sector, Material = keyMaterial,
            ObservedValue = obs.Observed, InferredValue = obs.Inferred, Observed = live, Inferred = !live || obs.Forecast,
            Confidence = confidence, Uncertainty = uncertainty, Version = version,
            FreshnessTicks = P2ReportFreshnessSeconds * (long)TicksPerSecond, Exclusive = exclusive,
            ExclusiveBuyer = exclusive ? buyer : null, PermittedBuyers = permitted, SoldBuyers = [],
            Subject = $"{kind} at {Spec(sector).Name}" + (keyMaterial is { } km ? $" / {km}" : ""),
            BasePrice = obs.BasePrice + (live ? 10 : 0), SiteRight = sight, RightsBasis = basis
        };
        (State.P2Reports ??= []).Add(report);
        EmitFact(SettlementFactKind.AgreementChanged, $"p2:report:{report.Id}",
            $"p2:report:{report.Id}:publish:{State.Tick}", actor: Banner.Freehold.ToString(),
            receiver: sector.Value.ToString(), beneficiary: Banner.Freehold, quantity: 1,
            destination: sector, material: keyMaterial,
            detail: $"kind={kind};version={version};observed={report.Observed};inferred={report.Inferred};method={report.Method};rights={basis}");
        return ActionResult.Accept($"Published report {report.Id} v{version} on {report.Subject}: " +
            $"observed [{report.ObservedValue}]; inferred [{report.InferredValue}]; {confidence}% confidence, " +
            $"{uncertainty}% uncertainty, method {report.Method}, rights {basis}, freshness {P2ReportFreshnessSeconds}s.");
    }

    public P2ReportSaleQuote P2QuoteReportSale(int id, Banner buyer)
    {
        if (State.P2Reports?.Find(r => r.Id == id) is not { } report)
            return new(id, 0, 0, 0, false, "Select a published observation report.");
        var age = (int)Math.Max(0, (State.Tick - report.Tick) / TicksPerSecond);
        var fresh = State.Tick - report.Tick <= report.FreshnessTicks;
        var price = Math.Max(1, report.BasePrice - age - report.Uncertainty / 2);
        if (!fresh) return new(id, 0, age, report.Uncertainty, false,
            $"Report is stale ({age}s old, freshness {report.FreshnessTicks / TicksPerSecond}s); refresh the observation before selling.");
        var telemetry = new RelayTelemetry();
        telemetry.Refresh(this);
        var reading = telemetry.Read(report.Sector);
        var chainIssue = P2ObservationChainIssueFor(report.Sector, reading);
        if (chainIssue == P2ObservationChainIssue.Disconnected)
            return new(id, 0, age, report.Uncertainty, fresh, "Observation chain disconnected; the report cannot be sold while sensors are dark.");
        if (chainIssue == P2ObservationChainIssue.Stale)
            return new(id, 0, age, report.Uncertainty, fresh, "Observation chain disconnected and last-known reading is stale.");
        if (buyer == Banner.Freehold || !Enum.IsDefined(buyer) || !report.PermittedBuyers.Contains((int)buyer))
            return new(id, price, age, report.Uncertainty, fresh, "That buyer is not permitted to purchase this report.");
        if (report.Exclusive && report.SoldBuyers.Count > 0 && !report.SoldBuyers.Contains((int)buyer))
            return new(id, price, age, report.Uncertainty, fresh, "Exclusive rights were already sold to another buyer.");
        if (report.SoldBuyers.Contains((int)buyer))
            return new(id, price, age, report.Uncertainty, fresh, "That buyer already purchased this report version; duplicate versions are refused.");
        if (State.Factions.FirstOrDefault(f => f.Banner == buyer) is not { } faction || faction.Credits < price)
            return new(id, price, age, report.Uncertainty, fresh, "Buyer cannot fund the report.");
        return new(id, price, age, report.Uncertainty, fresh, null);
    }

    public ActionResult P2SellReport(int id, Banner buyer)
    {
        var quote = P2QuoteReportSale(id, buyer);
        if (quote.Blocker is { } blocker) return ActionResult.Reject(blocker);
        var report = State.P2Reports!.Find(r => r.Id == id)!;
        var buyerFaction = State.Factions.First(f => f.Banner == buyer);
        buyerFaction.Credits -= quote.Price;
        Of(Banner.Freehold).Credits = checked(Of(Banner.Freehold).Credits + quote.Price);
        RecordEconomy(EconomyEntryKind.FactionActivity, report.Sector, buyer, EconomyAccount.Faction,
            EconomyAccount.Faction, quote.Price);
        report.SoldBuyers.Add((int)buyer);
        EmitFact(SettlementFactKind.AgreementChanged, $"p2:report:{report.Id}:{buyer}",
            $"p2:report:{report.Id}:{buyer}:{State.Tick}", actor: Banner.Freehold.ToString(),
            receiver: report.Sector.Value.ToString(), beneficiary: Banner.Freehold, quantity: 1,
            cost: quote.Price, destination: report.Sector, material: report.Material,
            detail: $"buyer={buyer};version={report.Version};exclusive={report.Exclusive};price={quote.Price};age={quote.AgeSeconds};uncertainty={report.Uncertainty}");
        return ActionResult.Accept($"Sold report {report.Id} v{report.Version} on {report.Subject} to " +
            $"{Catalog.Faction(buyer).Name} for {quote.Price:N0} cr ({quote.AgeSeconds}s old, {report.Uncertainty}% uncertainty).");
    }

    public string P2BuyerDecision(Banner buyer, SectorId sector, P2ReportKind kind, Material? material = null)
    {
        var reports = State.P2Reports;
        if (reports is null || !Valid(sector)) return "No verified lead; wait for an observation or request a scout.";
        var report = reports.Where(r => r.Kind == kind && r.Sector == sector &&
            (material is null || r.Material == material) && r.SoldBuyers.Contains((int)buyer))
            .OrderByDescending(r => r.Id).FirstOrDefault();
        if (report is null) return "No verified lead; wait for an observation or request a scout.";
        if (State.Tick - report.Tick > report.FreshnessTicks)
            return $"Lead stale ({report.Subject}); refresh the observation before acting.";
        if (kind == P2ReportKind.GeologicalDeposit && P2DepositValue(At(sector)) <= 0)
            return $"Lead invalid: deposit at {Spec(sector).Name} is exhausted; no action.";
        if (kind == P2ReportKind.GeologicalDeposit && State.DiscoverySites?.Any(s => s.Sector == sector && s.Status == DiscoveryStatus.Exhausted) == true)
            return $"Lead invalid: site at {Spec(sector).Name} is exhausted; no action.";
        if (At(sector).Port is null) return $"Report received for {Spec(sector).Name}; no feasible action (no port or route).";
        if (At(sector).Port is { } port && Hostile(Banner.Freehold, port.Owner))
            return $"Report received for {Spec(sector).Name}; no feasible action while jurisdiction is hostile.";
        if (!(report.ActedBuyers?.Contains((int)buyer) == true))
            return "No verified lead; wait for an observation or request a scout.";
        var label = Spec(sector).Name;
        return kind switch
        {
            P2ReportKind.CommercialShortage => $"Act on verified report {report.Id} v{report.Version}: book {material ?? Material.Cells} shipment to {label}",
            P2ReportKind.GeologicalDeposit => $"Act on verified report {report.Id} v{report.Version}: dispatch survey to {label}",
            P2ReportKind.CompetingShipments => $"Act on verified report {report.Id} v{report.Version}: pre-empt competing shipment to {label}",
            P2ReportKind.AssaultWarning or P2ReportKind.MilitaryRecon => $"Act on verified report {report.Id} v{report.Version}: post escort and reroute around {label}",
            P2ReportKind.NavigationHazard or P2ReportKind.PirateMonitoring => $"Act on verified report {report.Id} v{report.Version}: reroute traffic around {label}",
            P2ReportKind.MissingVessel => $"Act on verified report {report.Id} v{report.Version}: dispatch search to {label}",
            _ => $"Act on verified report {report.Id} v{report.Version}: scout {label}"
        };
    }

    public ActionResult P2ActOnReport(int id, Banner buyer)
    {
        if (State.P2Reports?.Find(r => r.Id == id) is not { } report)
            return ActionResult.Reject("Select a sold report.");
        if (!report.SoldBuyers.Contains((int)buyer))
            return ActionResult.Reject("That buyer has not purchased this report version.");
        if (State.Tick - report.Tick > report.FreshnessTicks)
            return ActionResult.Reject("Report is stale and cannot support a decision.");
        if (At(report.Sector).Port is null)
            return ActionResult.Reject("No feasible action: the report destination has no port or route.");
        if (At(report.Sector).Port is { } port && Hostile(Banner.Freehold, port.Owner))
            return ActionResult.Reject("No feasible action: jurisdiction is hostile.");
        if (report.Kind == P2ReportKind.GeologicalDeposit && P2DepositValue(At(report.Sector)) <= 0)
            return ActionResult.Reject("Lead invalid: the site is exhausted.");
        report.ActedBuyers ??= [];
        if (!report.ActedBuyers.Contains((int)buyer)) report.ActedBuyers.Add((int)buyer);
        var decision = P2BuyerDecision(buyer, report.Sector, report.Kind, report.Material);
        EmitFact(SettlementFactKind.AgreementChanged, $"p2:report-act:{report.Id}:{buyer}",
            $"p2:report-act:{report.Id}:{buyer}:{State.Tick}", actor: buyer.ToString(),
            receiver: report.Sector.Value.ToString(), beneficiary: buyer, quantity: 1,
            destination: report.Sector, material: report.Material,
            detail: $"report={report.Id};version={report.Version};changed_decision=true");
        return ActionResult.Accept(decision);
    }

    // ---------- 2F: route history, protection, expected net and manifest cover ----------
}

[Flags]
public enum P2CoverCause { None = 0, Theft = 1, HullLoss = 2, LateDelivery = 4, BlockedDeparture = 8 }

public enum P2LaneCause { Safe, Theft, HullLoss, Late, BlockedDeparture, Disposed }

public sealed class P2LaneEvent
{
    public int Id { get; set; }
    public long Tick { get; set; }
    public SectorId Source { get; set; }
    public SectorId Destination { get; set; }
    public P2LaneCause Cause { get; set; }
    public int CargoValue { get; set; }
    public bool Escorted { get; set; }
    public int EscortPostingId { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ShipmentKey { get; set; }
}

public sealed class P2ProtectionPosting
{
    public int Id { get; set; }
    public SectorId Source { get; set; }
    public SectorId Destination { get; set; }
    public int Bounty { get; set; }
    public Banner FundedBy { get; set; }
    public long CreatedTick { get; set; }
    public long ExpiresTick { get; set; }
    public int CoveragePercent { get; set; }
    public bool Active { get; set; }
    public bool Fulfilled { get; set; }
    public long FulfilledTick { get; set; }
    public long ClosedTick { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public ShipId? Carrier { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Note { get; set; }
}

public sealed class P2Policy
{
    public int Id { get; set; }
    public ShipId Ship { get; set; }
    public FreightId Freight { get; set; }
    public Banner Beneficiary { get; set; }
    public Material ManifestMaterial { get; set; }
    public int ManifestUnits { get; set; }
    public int DeclaredValue { get; set; }
    public int Ceiling { get; set; }
    public int Premium { get; set; }
    public int Deductible { get; set; }
    public P2CoverCause Cover { get; set; }
    public long BoundTick { get; set; }
    public bool Active { get; set; }
    public bool Claimed { get; set; }
    public int Paid { get; set; }
    public int Recovered { get; set; }
    public int CoveragePercent { get; set; }
    public int RouteLossPercent { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? LossKey { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? SalvageRights { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Note { get; set; }
}

public readonly record struct P2LaneRisk(SectorId Source, SectorId Destination, int Samples, int HullLosses, int Thefts,
    int Late, int Blocked, int LossPercent, int UncertaintyPercent, bool Covered, int Demand, string Guidance);

public readonly record struct P2ProtectionQuote(SectorId Source, SectorId Destination, int Bounty, int CoveragePercent,
    int Demand, bool Covered, string? Blocker);

public readonly record struct P2LaneNet(SectorId Source, SectorId Destination, int Revenue, int Wages, int Tolls,
    int Premium, int ExpectedLoss, int Net, bool Covered, int CoveragePercent, SectorId? DetourDestination,
    int DetourNet, string Recommendation);

public readonly record struct P2PolicyQuote(int Premium, int Deductible, int Ceiling, int MaximumCover,
    int RouteLossPercent, int Samples, int UncertaintyPercent, int EscortCoveragePercent, string? Blocker);

public sealed partial class CampaignState
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<P2LaneEvent>? P2LaneEvents { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<P2ProtectionPosting>? P2ProtectionPostings { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<P2Policy>? P2Policies { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int P2InsuranceReserve { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<string, int>? P2UsedLossKeys { get; set; }
}

public sealed partial class Campaign
{
    public const int P2LaneEventCapacity = 400;
    public const int P2ProtectionSeconds = 180;

    public IReadOnlyList<P2LaneEvent> P2LaneEvents => State.P2LaneEvents ?? (IReadOnlyList<P2LaneEvent>)[];

    public P2Policy? P2FindPolicy(int id) => State.P2Policies?.Find(p => p.Id == id);

    private static string P2LaneOutcome(P2LaneCause cause) => cause switch
    {
        P2LaneCause.Safe => "safe",
        P2LaneCause.Theft or P2LaneCause.HullLoss => "loss",
        P2LaneCause.Late => "late",
        P2LaneCause.BlockedDeparture => "blocked",
        _ => "departed"
    };

    private P2LaneEvent P2AddLaneEvent(SectorId source, SectorId destination, P2LaneCause cause, int cargoValue,
        bool escorted, string? shipmentKey, int postingId = 0)
    {
        var list = State.P2LaneEvents ??= [];
        var item = new P2LaneEvent
        {
            Id = P2NextId(), Tick = State.Tick, Source = source, Destination = destination, Cause = cause,
            CargoValue = Math.Max(0, cargoValue), Escorted = escorted, EscortPostingId = postingId,
            ShipmentKey = string.IsNullOrWhiteSpace(shipmentKey) ? null : shipmentKey
        };
        list.Add(item);
        if (list.Count > P2LaneEventCapacity) list.RemoveAt(0);
        if (cause != P2LaneCause.Disposed)
            RecordRouteObservation(source, destination, P2LaneOutcome(cause), item.CargoValue, escorted);
        return item;
    }

    public ActionResult P2RecordLaneEvent(SectorId source, SectorId destination, P2LaneCause cause, int cargoValue,
        bool escorted = false, string shipmentKey = "")
    {
        if (!Valid(source) || !Valid(destination) || source == destination || !Enum.IsDefined(cause) || cargoValue < 0)
            return ActionResult.Reject("Choose distinct sectors, a valid cause and a non-negative cargo value.");
        if (cause != P2LaneCause.Safe && cause != P2LaneCause.Disposed && !string.IsNullOrWhiteSpace(shipmentKey))
        {
            var used = State.P2UsedLossKeys ??= [];
            if (used.ContainsKey(shipmentKey))
                return ActionResult.Reject($"Self-generated duplicate loss rejected: shipment {shipmentKey} was already recorded.");
            used[shipmentKey] = 0;
        }
        var item = P2AddLaneEvent(source, destination, cause, cargoValue, escorted, shipmentKey);
        if (cause is P2LaneCause.Theft or P2LaneCause.HullLoss && State.P2ProtectionPostings is { } postings)
            foreach (var posting in postings)
                if (posting.Active && posting.Source == source && posting.Destination == destination)
                    item.EscortPostingId = posting.Id;
        EmitFact(SettlementFactKind.AgreementChanged, $"p2:lane:{source.Value}:{destination.Value}",
            $"p2:lane:{item.Id}:{cause}:{State.Tick}", actor: Banner.Freehold.ToString(),
            receiver: destination.Value.ToString(), beneficiary: Banner.Freehold, quantity: 1, cost: cargoValue,
            origin: source, destination: destination,
            detail: $"cause={cause};escorted={escorted};key={(string.IsNullOrWhiteSpace(shipmentKey) ? "none" : shipmentKey)}");
        return ActionResult.Accept($"Recorded {cause} on {Spec(source).Name}->{Spec(destination).Name} " +
            $"(cargo value {cargoValue:n0} cr, escorted={escorted}); lane demand {P2LaneDemand(source, destination)}.");
    }

    public int P2LaneDemand(SectorId source, SectorId destination)
    {
        var score = 0;
        foreach (var item in State.P2LaneEvents ?? [])
        {
            if (item.Source != source || item.Destination != destination) continue;
            score = item.Cause switch
            {
                P2LaneCause.Safe => Math.Max(0, score - 2),
                P2LaneCause.Theft or P2LaneCause.HullLoss => score + 3,
                P2LaneCause.Late or P2LaneCause.BlockedDeparture => score + 1,
                _ => score
            };
        }
        return score;
    }

    public P2LaneRisk P2LaneRisk(SectorId source, SectorId destination)
    {
        var rows = (State.P2LaneEvents ?? []).Where(e => e.Source == source && e.Destination == destination).ToList();
        if (rows.Count == 0)
        {
            var legacy = (State.RouteObservations ?? []).Where(o => o.Source == source && o.Destination == destination).ToList();
            var legacyLoss = legacy.Count(o => o.Outcome == "loss");
            var legacySamples = legacy.Count;
            var legacyPercent = legacySamples == 0 ? 0 : (int)Math.Round(100.0 * legacyLoss / legacySamples);
            var legacyUncertainty = legacySamples >= RouteRiskSampleFloor ? Math.Max(5, 60 / legacySamples) : 100;
            var legacyCovered = State.P2ProtectionPostings?.Any(p => p.Active && p.Source == source && p.Destination == destination) == true ||
                legacy.Count(o => o.Escorted) * 2 >= Math.Max(1, legacySamples);
            return new(source, destination, legacySamples, legacyLoss, 0, legacy.Count(o => o.Outcome == "late"),
                legacy.Count(o => o.Outcome == "blocked"), legacyPercent, legacyUncertainty, legacyCovered, 0,
                legacySamples == 0 ? "New lane: sample size 0, high uncertainty; price without a track record." :
                legacyLoss >= 2 ? "Repeated losses: fund escort protection or compare a safer detour." :
                "Observed route is stable.");
        }
        var samples = rows.Count;
        var hull = rows.Count(e => e.Cause == P2LaneCause.HullLoss);
        var thefts = rows.Count(e => e.Cause == P2LaneCause.Theft);
        var late = rows.Count(e => e.Cause == P2LaneCause.Late);
        var blocked = rows.Count(e => e.Cause == P2LaneCause.BlockedDeparture);
        var losses = hull + thefts;
        var percent = samples == 0 ? 0 : (int)Math.Round(100.0 * losses / samples);
        var uncertainty = samples >= RouteRiskSampleFloor ? Math.Max(5, 60 / samples) : 100;
        var covered = State.P2ProtectionPostings?.Any(p => p.Active && p.Source == source && p.Destination == destination) == true ||
            rows.Count(e => e.Escorted) * 2 >= Math.Max(1, samples);
        var demand = P2LaneDemand(source, destination);
        var guidance = demand >= 4 ? "Repeated losses: fund escort protection or compare a safer detour." :
            late > 0 ? "Deliveries have been late: add schedule slack." :
            blocked > 0 ? "Blocked departures observed: verify lane access." : "Observed route is safe.";
        return new(source, destination, samples, hull, thefts, late, blocked, percent, uncertainty, covered, demand, guidance);
    }

    public P2ProtectionQuote P2QuoteProtection(SectorId source, SectorId destination)
    {
        if (!Valid(source) || !Valid(destination) || source == destination ||
            !FindLane(source, destination, Banner.Freehold, false, out _, out _))
            return new(source, destination, 0, 0, 0, false, "Select a lane with an open route.");
        if (At(source).Port is not { Owner: Banner.Freehold } port)
            return new(source, destination, 0, 0, 0, false, "Protection posting needs an owned Freehold source port to fund it.");
        if (State.P2ProtectionPostings?.Any(p => p.Active && p.Source == source && p.Destination == destination) == true)
            return new(source, destination, 0, 0, 0, true, "A protection posting is already active on that lane.");
        var demand = P2LaneDemand(source, destination);
        var risk = P2LaneRisk(source, destination);
        if (demand <= 0 && risk.HullLosses + risk.Thefts < 2)
            return new(source, destination, 0, 0, demand, false, "No repeated loss demand on that lane; ordinary freight remains uninsured and unescorted.");
        var bounty = Math.Min(200, 40 + demand * 10 + risk.UncertaintyPercent / 20);
        var coverage = Math.Min(90, 40 + demand * 10);
        if (port.Funds < bounty)
            return new(source, destination, bounty, coverage, demand, false, $"Source port needs {bounty:N0} cr to fund the posting.");
        return new(source, destination, bounty, coverage, demand, false, null);
    }

    public ActionResult P2FundProtection(SectorId source, SectorId destination)
    {
        var quote = P2QuoteProtection(source, destination);
        if (quote.Blocker is { } blocker) return ActionResult.Reject(blocker);
        var sourcePort = At(source).Port!;
        if (At(destination).Port is not { } destPort)
            return ActionResult.Reject("Destination port must exist to hold the protection escrow.");
        sourcePort.Funds -= quote.Bounty;
        destPort.Funds = checked(destPort.Funds + quote.Bounty);
        var posting = new P2ProtectionPosting
        {
            Id = P2NextId(), Source = source, Destination = destination, Bounty = quote.Bounty,
            FundedBy = Banner.Freehold, CreatedTick = State.Tick, ExpiresTick = State.Tick + P2ProtectionSeconds * TicksPerSecond,
            CoveragePercent = quote.CoveragePercent, Active = true,
            Note = $"escrow {quote.Bounty} cr at {Spec(destination).Name}; coverage {quote.CoveragePercent}%"
        };
        (State.P2ProtectionPostings ??= []).Add(posting);
        RecordEconomy(EconomyEntryKind.Services, destination, Banner.Freehold, EconomyAccount.Exchange,
            EconomyAccount.Exchange, quote.Bounty);
        EmitFact(SettlementFactKind.AgreementChanged, $"p2:protection:{posting.Id}",
            $"p2:protection:{posting.Id}:fund:{State.Tick}", actor: Banner.Freehold.ToString(),
            receiver: destination.Value.ToString(), beneficiary: Banner.Freehold, quantity: 1, cost: quote.Bounty,
            origin: source, destination: destination, detail: $"bounty={quote.Bounty};coverage={quote.CoveragePercent}%;demand={quote.Demand}");
        return ActionResult.Accept($"Funded protection posting {posting.Id} on {Spec(source).Name}->" +
            $"{Spec(destination).Name}: {quote.Bounty} cr escrowed, {quote.CoveragePercent}% escort coverage for {P2ProtectionSeconds}s.");
    }

    public ActionResult P2FulfillProtection(int postingId, ShipId escortShip)
    {
        if (State.P2ProtectionPostings?.Find(p => p.Id == postingId) is not { Active: true } posting)
            return ActionResult.Reject("Select an active protection posting.");
        if (Find(escortShip) is not { Alive: true } escort)
            return ActionResult.Reject("Select a living escort vessel.");
        if (At(posting.Destination).Port is not { } destPort || destPort.Funds < posting.Bounty)
            return ActionResult.Reject("Escrow at the destination port cannot settle the bounty.");
        destPort.Funds -= posting.Bounty;
        Of(escort.Banner).Credits = checked(Of(escort.Banner).Credits + posting.Bounty);
        RecordEconomy(EconomyEntryKind.Services, posting.Destination, escort.Banner, EconomyAccount.Exchange,
            EconomyAccount.Faction, posting.Bounty, ship: escort.Id);
        posting.Carrier = escort.Id;
        posting.Active = false;
        posting.Fulfilled = true;
        posting.FulfilledTick = State.Tick;
        posting.ClosedTick = State.Tick;
        posting.Note = $"Fulfilled by {escort.Name}; bounty {posting.Bounty} cr paid once.";
        foreach (var request in State.EscortRequests ?? [])
            if (request.Source == posting.Source && request.Destination == posting.Destination) request.Fulfilled = true;
        EmitFact(SettlementFactKind.EscortCompleted, $"p2:protection:{posting.Id}",
            $"p2:protection:{posting.Id}:fulfilled:{State.Tick}", actor: escort.Banner.ToString(),
            receiver: posting.Destination.Value.ToString(), beneficiary: escort.Banner, quantity: 1,
            cost: posting.Bounty, ship: escort.Id, origin: posting.Source, destination: posting.Destination,
            detail: $"coverage={posting.CoveragePercent}%;bounty_paid={posting.Bounty}");
        return ActionResult.Accept($"Protection posting {posting.Id} fulfilled by {escort.Name}; {posting.Bounty} cr bounty paid " +
            $"once; lane coverage {posting.CoveragePercent}%.");
    }

    private P2LaneNet P2NetFor(SectorId source, SectorId destination, int cargoValue, int offeredRevenue)
    {
        var hops = FindLane(source, destination, Banner.Freehold, false, out _, out var h) ? Math.Max(1, h) : 1;
        var wages = 40;
        var tolls = hops * 10;
        var risk = P2LaneRisk(source, destination);
        var posting = State.P2ProtectionPostings?.Where(p => p.Active && p.Source == source && p.Destination == destination)
            .OrderByDescending(p => p.CoveragePercent).FirstOrDefault();
        var coverage = posting?.CoveragePercent ?? (risk.Covered ? 35 : 0);
        var basePremium = Math.Max(0, cargoValue * (4 + risk.LossPercent * 2 + risk.UncertaintyPercent / 20) / 100);
        var premium = Math.Max(0, basePremium * (100 - coverage) / 100);
        var expectedLoss = Math.Max(0, cargoValue * risk.LossPercent / 100 * (100 - coverage) / 100);
        var net = offeredRevenue - wages - tolls - premium - expectedLoss;
        return new(source, destination, offeredRevenue, wages, tolls, premium, expectedLoss, net,
            coverage > 0, coverage, null, int.MinValue, "");
    }

    public P2LaneNet P2CompareLaneNet(SectorId source, SectorId destination, int cargoValue, int offeredRevenue,
        SectorId? detourDestination = null)
    {
        if (!Valid(source) || !Valid(destination) || destination == source || cargoValue < 0)
            return new(source, destination, offeredRevenue, 0, 0, 0, 0, 0, false, 0, null, 0, "Select a valid lane and cargo value.");
        var direct = P2NetFor(source, destination, cargoValue, offeredRevenue);
        SectorId? detour = detourDestination;
        if (detour is null)
        {
            SectorId best = default;
            var bestRisk = int.MaxValue;
            foreach (var sector in State.Sectors)
            {
                if (sector.Id == destination || sector.Id == source || sector.Port is not { } port ||
                    !Accessible(Banner.Freehold, sector.Id) || !FindLane(source, sector.Id, Banner.Freehold, false, out _, out _)) continue;
                var risk = P2LaneRisk(source, sector.Id);
                var score = risk.LossPercent * 2 + (risk.HullLosses + risk.Thefts) * 20 + risk.UncertaintyPercent / 4;
                if (score >= bestRisk) continue;
                bestRisk = score;
                best = sector.Id;
            }
            if (best != default) detour = best;
        }
        if (detour is { } alt && alt != destination)
        {
            var second = P2NetFor(source, alt, cargoValue, offeredRevenue);
            var recommendation = second.Net > direct.Net
                ? $"Safer detour via {Spec(alt).Name} nets {second.Net:N0} cr vs direct {direct.Net:N0} cr after wages, tolls, premium and replacement exposure."
                : $"Direct route nets {direct.Net:N0} cr vs detour via {Spec(alt).Name} {second.Net:N0} cr; direct remains preferred.";
            return direct with { DetourDestination = alt, DetourNet = second.Net, Recommendation = recommendation };
        }
        return direct with { Recommendation = $"No safer detour available; direct route nets {direct.Net:N0} cr after wages, tolls, premium and replacement exposure." };
    }

    public P2PolicyQuote P2QuotePolicy(ShipId shipId, int declaredValue, P2CoverCause cover)
    {
        if (Find(shipId) is not { Alive: true } ship || ship.Freight is not { } freight)
            return new(0, 0, 0, 0, 0, 0, 0, 0, "Bind insurance to an active freight manifest at loading.");
        if (freight.Phase != FreightPhase.Loaded)
            return new(0, 0, 0, 0, 0, 0, 0, 0, "Bind the policy to a manifest at loading (freight must be loaded).");
        if (declaredValue is < 1 or > 3000 || cover == P2CoverCause.None ||
            (cover & ~(P2CoverCause.Theft | P2CoverCause.HullLoss | P2CoverCause.LateDelivery | P2CoverCause.BlockedDeparture)) != 0)
            return new(0, 0, 0, 0, 0, 0, 0, 0, "Choose 1–3000 cr declared value and valid covered causes.");
        if (State.P2Policies?.Any(p => p.Active && p.Freight == freight.Id) == true)
            return new(0, 0, 0, 0, 0, 0, 0, 0, "This manifest already has an active policy.");
        var risk = P2LaneRisk(freight.Terms.Supplier, freight.Terms.Destination);
        var posting = State.P2ProtectionPostings?.Where(p => p.Active && p.Source == freight.Terms.Supplier && p.Destination == freight.Terms.Destination)
            .OrderByDescending(p => p.CoveragePercent).FirstOrDefault();
        var coverage = posting?.CoveragePercent ?? (risk.Covered ? 35 : 0);
        var rate = 4 + risk.LossPercent * 2 + risk.UncertaintyPercent / 20 +
            (cover.HasFlag(P2CoverCause.Theft) ? 2 : 0) + (cover.HasFlag(P2CoverCause.LateDelivery) ? 1 : 0) +
            (cover.HasFlag(P2CoverCause.BlockedDeparture) ? 1 : 0);
        rate = Math.Max(1, rate - coverage / 12);
        var premium = Math.Max(6, declaredValue * rate / 100);
        var deductible = Math.Max(1, declaredValue / 10);
        var ceiling = declaredValue;
        var maxCover = Math.Max(0, Math.Min(ceiling - deductible, State.P2InsuranceReserve + premium));
        string? blocker = Of(ship.Banner).Credits < premium ? $"Insurance premium needs {premium:N0} cr." : null;
        return new(premium, deductible, ceiling, maxCover, risk.LossPercent, risk.Samples, risk.UncertaintyPercent, coverage, blocker);
    }

    public ActionResult P2BindPolicy(ShipId shipId, int declaredValue, P2CoverCause cover)
    {
        var quote = P2QuotePolicy(shipId, declaredValue, cover);
        if (quote.Blocker is { } blocker) return ActionResult.Reject(blocker);
        var ship = Find(shipId)!;
        var freight = ship.Freight!;
        Of(ship.Banner).Credits -= quote.Premium;
        State.P2InsuranceReserve = checked(State.P2InsuranceReserve + quote.Premium);
        RecordEconomy(EconomyEntryKind.Services, freight.Terms.Destination, ship.Banner,
            EconomyAccount.Faction, EconomyAccount.Exchange, quote.Premium);
        var policy = new P2Policy
        {
            Id = P2NextId(), Ship = ship.Id, Freight = freight.Id, Beneficiary = ship.Banner,
            ManifestMaterial = freight.Terms.Material, ManifestUnits = freight.Terms.Units,
            DeclaredValue = declaredValue, Ceiling = quote.Ceiling, Premium = quote.Premium,
            Deductible = quote.Deductible, Cover = cover, BoundTick = State.Tick, Active = true,
            CoveragePercent = quote.EscortCoveragePercent, RouteLossPercent = quote.RouteLossPercent,
            SalvageRights = "Insurer holds salvage rights on paid total loss",
            Note = $"bound to manifest {freight.Id}: {freight.Terms.Units} t {freight.Terms.Material}; causes={cover}"
        };
        (State.P2Policies ??= []).Add(policy);
        EmitFact(SettlementFactKind.AgreementChanged, $"p2:policy:{policy.Id}", $"p2:policy:{policy.Id}:bound:{State.Tick}",
            actor: ship.Banner.ToString(), receiver: freight.Terms.Destination.Value.ToString(), beneficiary: ship.Banner,
            quantity: freight.Terms.Units, cost: quote.Premium, ship: ship.Id,
            origin: freight.Terms.Supplier, destination: freight.Terms.Destination, material: freight.Terms.Material,
            detail: $"ceiling={policy.Ceiling};deductible={policy.Deductible};causes={cover};reserve={State.P2InsuranceReserve}");
        return ActionResult.Accept($"Policy {policy.Id} bound to manifest {freight.Id} ({policy.ManifestUnits} t {policy.ManifestMaterial}): " +
            $"ceiling {policy.Ceiling} cr, deductible {policy.Deductible} cr, premium {policy.Premium} cr, " +
            $"causes {cover}, escort coverage {policy.CoveragePercent}%, maximum cover {quote.MaximumCover} cr from finite reserve.");
    }

    public ActionResult P2ReportLoss(ShipId shipId, P2CoverCause cause, int lossValue, int salvageValue, string shipmentKey)
    {
        if (Find(shipId) is not { Alive: true } ship) return ActionResult.Reject("Select a living vessel with a manifest.");
        if (!Enum.IsDefined(cause) || cause == P2CoverCause.None || cause is not (P2CoverCause.Theft or P2CoverCause.HullLoss or P2CoverCause.LateDelivery or P2CoverCause.BlockedDeparture))
            return ActionResult.Reject("Choose a single covered loss cause.");
        if (lossValue <= 0 || salvageValue < 0) return ActionResult.Reject("Verified loss needs a positive loss value and non-negative salvage.");
        if (string.IsNullOrWhiteSpace(shipmentKey)) return ActionResult.Reject("A verified loss needs the shipment key so duplicate losses can be rejected.");
        var usedKeys = State.P2UsedLossKeys ??= [];
        if (usedKeys.ContainsKey(shipmentKey))
            return ActionResult.Reject($"Duplicate loss rejected: shipment {shipmentKey} is already recorded; no second payment.");
        var freightId = ship.Freight?.Id ?? ship.LastFreight?.Id;
        if (freightId is null) return ActionResult.Reject("Verified loss must reference a manifest.");
        var policy = State.P2Policies?.Where(p => p.Ship == shipId && p.Freight == freightId).OrderByDescending(p => p.Id).FirstOrDefault();
        if (policy?.Claimed == true) return ActionResult.Reject("This policy already paid for its loss; duplicate claim rejected.");
        FreightTerms terms;
        if (ship.Freight is { } job)
        {
            terms = job.Terms;
            ship.Freight = null;
            var outcome = cause switch
            {
                P2CoverCause.LateDelivery => FreightOutcome.Expired,
                P2CoverCause.BlockedDeparture => FreightOutcome.AccessLost,
                P2CoverCause.Theft => FreightOutcome.AccessLost,
                _ => FreightOutcome.VesselLost
            };
            ship.LastFreight = new FreightReceipt(job.Id, terms, outcome, State.Tick);
        }
        else if (ship.LastFreight is { } receipt)
        {
            if (receipt.Outcome == FreightOutcome.Delivered)
                return ActionResult.Reject("Manifest already delivered safely; no loss can be reported.");
            terms = receipt.Terms;
        }
        else return ActionResult.Reject("Verified loss must reference a manifest.");

        // Physical cargo accounting: stolen or destroyed manifest cargo leaves the hold once.
        if (cause is P2CoverCause.Theft or P2CoverCause.HullLoss)
        {
            var units = Math.Min(terms.Units, ship.Cargo[terms.Material]);
            if (units > 0)
            {
                ship.Cargo = ship.Cargo.Add(terms.Material, -units);
                RecordEconomy(EconomyEntryKind.Destruction, ship.Sector, ship.Banner, EconomyAccount.Vessel,
                    EconomyAccount.Consumed, material: terms.Material, units: units, ship: ship.Id);
            }
        }
        usedKeys[shipmentKey] = policy?.Id ?? 0;
        var escorted = State.P2ProtectionPostings?.Any(p => p.Active && p.Source == terms.Supplier && p.Destination == terms.Destination) == true;
        var laneEvent = P2AddLaneEvent(terms.Supplier, terms.Destination, cause switch
        {
            P2CoverCause.Theft => P2LaneCause.Theft, P2CoverCause.HullLoss => P2LaneCause.HullLoss,
            P2CoverCause.LateDelivery => P2LaneCause.Late, _ => P2LaneCause.BlockedDeparture
        }, lossValue, escorted, shipmentKey, policy?.Id ?? 0);
        var paid = 0;
        if (policy is not null)
        {
            policy.Active = false;
            policy.LossKey = shipmentKey;
            if (!policy.Cover.HasFlag(cause))
            {
                policy.Note = $"Closed without claim: {cause} is not a covered cause ({policy.Cover}).";
                EmitFact(SettlementFactKind.AgreementChanged, $"p2:policy:{policy.Id}",
                    $"p2:policy:{policy.Id}:closed:{State.Tick}", actor: ship.Banner.ToString(),
                    receiver: terms.Destination.Value.ToString(), beneficiary: policy.Beneficiary,
                    ship: ship.Id, detail: $"cause={cause};covered=false;paid=0;freight={policy.Freight.Value}");
            }
            else
            {
                var basePay = Math.Min(policy.Ceiling, Math.Min(policy.DeclaredValue, lossValue)) - policy.Deductible;
                var afterRecovery = Math.Max(0, basePay - salvageValue);
                paid = Math.Min(State.P2InsuranceReserve, afterRecovery);
                if (paid > 0)
                {
                    State.P2InsuranceReserve -= paid;
                    Of(policy.Beneficiary).Credits = checked(Of(policy.Beneficiary).Credits + paid);
                    RecordEconomy(EconomyEntryKind.FreightRelease, terms.Destination, policy.Beneficiary,
                        EconomyAccount.Escrow, EconomyAccount.Faction, paid, ship: ship.Id, freight: policy.Freight);
                }
                policy.Paid = paid;
                policy.Claimed = true;
                policy.Recovered = 0;
                policy.SalvageRights = salvageValue > 0
                    ? $"Pre-claim salvage {salvageValue} cr offset the loss; insurer holds residual salvage"
                    : "Insurer holds salvage rights on the paid loss";
                policy.Note = $"Verified {cause} loss; recovery {salvageValue} cr subtracted; paid {paid} cr once from finite reserve.";
                EmitFact(SettlementFactKind.AgreementChanged, $"p2:policy:{policy.Id}",
                    $"p2:policy:{policy.Id}:claim:{State.Tick}", actor: ship.Banner.ToString(),
                    receiver: terms.Destination.Value.ToString(), beneficiary: policy.Beneficiary,
                    quantity: terms.Units, cost: paid, ship: ship.Id,
                    origin: terms.Supplier, destination: terms.Destination, material: terms.Material,
                    detail: $"cause={cause};covered=true;loss={lossValue};salvage={salvageValue};deductible={policy.Deductible};paid={paid};reserve={State.P2InsuranceReserve}");
            }
        }
        else
        {
            EmitFact(SettlementFactKind.AgreementChanged, $"p2:uninsured:{laneEvent.Id}",
                $"p2:uninsured:{laneEvent.Id}:{State.Tick}", actor: ship.Banner.ToString(),
                receiver: terms.Destination.Value.ToString(), beneficiary: ship.Banner, ship: ship.Id,
                origin: terms.Supplier, destination: terms.Destination, material: terms.Material,
                detail: $"cause={cause};covered=false;paid=0;uninsured_ordinary_freight_preserved=true");
        }
        return ActionResult.Accept($"Recorded {cause} loss on {terms.Supplier}->{terms.Destination} " +
            $"(key {shipmentKey}): cargo value {lossValue} cr, salvage {salvageValue} cr; " +
            (policy is null ? "uninsured; no payout." : paid > 0 ? $"policy {policy.Id} paid {paid} cr once, reserve {State.P2InsuranceReserve} cr." :
                $"policy {policy.Id} closed without payment.") +
            $" Lane demand {P2LaneDemand(terms.Supplier, terms.Destination)}.");
    }

    public ActionResult P2RecoverProperty(int policyId, int value)
    {
        if (State.P2Policies?.Find(p => p.Id == policyId) is not { } policy)
            return ActionResult.Reject("Select a settled policy.");
        if (!policy.Claimed) return ActionResult.Reject("No paid claim exists to settle recovered property against.");
        if (value <= 0) return ActionResult.Reject("Recovered value must be positive.");
        var remaining = policy.Paid - policy.Recovered;
        if (remaining <= 0) return ActionResult.Reject("This claim is already fully recovered.");
        var claw = Math.Min(remaining, Math.Min(value, Math.Max(0, Of(policy.Beneficiary).Credits)));
        if (claw <= 0) return ActionResult.Reject("Beneficiary has no credits to return against the claim.");
        Of(policy.Beneficiary).Credits -= claw;
        State.P2InsuranceReserve = checked(State.P2InsuranceReserve + claw);
        policy.Recovered += claw;
        policy.Note = $"Later recovered property settled {claw} cr against the paid claim.";
        RecordEconomy(EconomyEntryKind.FreightRelease, Catalog.Home, policy.Beneficiary, EconomyAccount.Faction,
            EconomyAccount.Escrow, claw);
        EmitFact(SettlementFactKind.AgreementChanged, $"p2:policy:{policy.Id}:recovery",
            $"p2:policy:{policy.Id}:recovery:{State.Tick}", actor: policy.Beneficiary.ToString(),
            receiver: Catalog.Home.Value.ToString(), beneficiary: policy.Beneficiary,
            cost: claw, detail: $"policy={policy.Id};recovery={claw};reserve={State.P2InsuranceReserve}");
        return ActionResult.Accept($"Recovered property settled {claw:N0} cr against policy {policy.Id}; " +
            $"remaining unrecovered claim {policy.Paid - policy.Recovered:N0} cr.");
    }

    public ActionResult P2VoluntaryDisposal(ShipId shipId)
    {
        if (Find(shipId) is not { Alive: true } ship || ship.Freight is not { } job)
            return ActionResult.Reject("Select a vessel carrying a loaded freight manifest to dispose of.");
        if (job.Phase != FreightPhase.Loaded) return ActionResult.Reject("Only a loaded manifest can be voluntarily disposed.");
        var terms = job.Terms;
        var disposed = Math.Min(terms.Units, ship.Cargo[terms.Material]);
        if (disposed > 0)
        {
            ship.Cargo = ship.Cargo.Add(terms.Material, -disposed);
            AddDebris(At(ship.Sector), ship.Position, ship.Velocity, terms.Material, disposed);
            RecordEconomy(EconomyEntryKind.Destruction, ship.Sector, ship.Banner, EconomyAccount.Vessel,
                EconomyAccount.Debris, material: terms.Material, units: disposed, ship: ship.Id);
        }
        ship.Freight = null;
        ship.LastFreight = new FreightReceipt(job.Id, terms, FreightOutcome.Cancelled, State.Tick);
        var policy = State.P2Policies?.Where(p => p.Ship == shipId && p.Freight == job.Id && p.Active).OrderByDescending(p => p.Id).FirstOrDefault();
        if (policy is not null)
        {
            policy.Active = false;
            policy.Note = "Voluntary disposal is not a covered loss; policy closed with no claim and premium retained.";
        }
        P2AddLaneEvent(terms.Supplier, terms.Destination, P2LaneCause.Disposed, 0, false, $"disposal:{job.Id.Value}");
        EmitFact(SettlementFactKind.FreightClosed, $"p2:disposal:{job.Id.Value}",
            $"p2:disposal:{job.Id.Value}:{State.Tick}", actor: ship.Id.Value.ToString(),
            receiver: terms.Destination.Value.ToString(), beneficiary: ship.Banner, quantity: disposed,
            ship: ship.Id, origin: terms.Supplier, destination: terms.Destination, material: terms.Material,
            detail: $"voluntary_disposal=true;paid=0;debris={disposed};hull_loss=false;policy={policy?.Id ?? 0}");
        return ActionResult.Accept($"Voluntary disposal of {disposed} t {terms.Material} into debris; " +
            $"distinct from hull loss, policy {(policy is null ? "none" : policy.Id.ToString())} pays nothing.");
    }

    public ActionResult P2CompleteSafeManifestArrival(ShipId shipId)
    {
        if (Find(shipId) is not { Alive: true } ship || ship.Freight is not { } job)
            return ActionResult.Reject("Select a vessel carrying an active manifest.");
        var terms = job.Terms;
        if (job.Phase != FreightPhase.Loaded) return ActionResult.Reject("Manifest is not loaded for arrival.");
        if (ship.Sector != terms.Destination || ship.TransitSeconds != 0 || At(terms.Destination).Port is not { } port ||
            port.Owner != terms.Receiver || !Accessible(ship.Banner, terms.Destination))
            return ActionResult.Reject($"Reach the berth at {Spec(terms.Destination).Name} to complete the manifest.");
        if (ship.Cargo[terms.Material] < terms.Units || port.WarehouseCapacity - port.Stock.Total < terms.Units)
            return ActionResult.Reject("Safe arrival needs the contracted cargo and reserved depot room.");
        ship.Cargo = ship.Cargo.Add(terms.Material, -terms.Units);
        port.Stock = port.Stock.Add(terms.Material, terms.Units);
        RecordStockFlow(port, terms.Material, StockPool.Depot, terms.Units);
        Of(ship.Banner).Credits = checked(Of(ship.Banner).Credits + terms.Payout + terms.Collateral);
        RecordEconomy(EconomyEntryKind.FreightDelivery, terms.Destination, ship.Banner, EconomyAccount.Escrow,
            EconomyAccount.Faction, terms.Payout + terms.Collateral, ship: ship.Id, freight: job.Id);
        ship.Freight = null;
        ship.LastFreight = new FreightReceipt(job.Id, terms, FreightOutcome.Delivered, State.Tick);
        ship.Deliveries++;
        ship.LifetimeMargin += terms.Payout - terms.Purchase;
        P2AddLaneEvent(terms.Supplier, terms.Destination, P2LaneCause.Safe, terms.Payout, false, $"manifest:{job.Id.Value}");
        var policy = State.P2Policies?.Where(p => p.Ship == shipId && p.Freight == job.Id && p.Active).OrderByDescending(p => p.Id).FirstOrDefault();
        if (policy is not null)
        {
            policy.Active = false;
            policy.Note = "Safe arrival; no claim. Premium retained in finite reserve.";
        }
        EmitFact(SettlementFactKind.FreightDelivered, $"p2:safe:{job.Id.Value}",
            $"p2:safe:{job.Id.Value}:{State.Tick}", actor: ship.Id.Value.ToString(),
            receiver: terms.Destination.Value.ToString(), beneficiary: ship.Banner, quantity: terms.Units,
            cost: terms.Payout, ship: ship.Id, origin: terms.Supplier, destination: terms.Destination,
            material: terms.Material, detail: $"outcome=Delivered;policy={policy?.Id ?? 0};claim=0");
        return ActionResult.Accept($"Manifest {job.Id} arrived safely with {terms.Units} t {terms.Material}; " +
            $"payout {terms.Payout:N0} cr received; policy {(policy is null ? "none" : policy.Id.ToString())} closed without claim.");
    }

    public ActionResult P2RecordSafeArrival(SectorId source, SectorId destination, string shipmentKey = "")
    {
        if (!Valid(source) || !Valid(destination) || source == destination)
            return ActionResult.Reject("Choose distinct sectors for a safe arrival.");
        var item = P2AddLaneEvent(source, destination, P2LaneCause.Safe, 0, false, shipmentKey);
        EmitFact(SettlementFactKind.AgreementChanged, $"p2:safe-lane:{source.Value}:{destination.Value}",
            $"p2:safe-lane:{item.Id}:{State.Tick}", actor: Banner.Freehold.ToString(),
            receiver: destination.Value.ToString(), beneficiary: Banner.Freehold, origin: source, destination: destination,
            detail: $"cause=Safe;demand_after={P2LaneDemand(source, destination)}");
        var demand = P2LaneDemand(source, destination);
        foreach (var posting in State.P2ProtectionPostings ?? [])
        {
            if (!posting.Active || posting.Source != source || posting.Destination != destination) continue;
            if (demand > 0) continue;
            if (At(posting.Destination).Port is { } dest && At(posting.Source).Port is { } src &&
                dest.Funds >= posting.Bounty && State.Tick > posting.CreatedTick)
            {
                dest.Funds -= posting.Bounty;
                src.Funds = checked(src.Funds + posting.Bounty);
                posting.Active = false;
                posting.ClosedTick = State.Tick;
                posting.Note = "Escort demand decayed after safe arrivals; bounty escrow returned to source port.";
            }
        }
        return ActionResult.Accept($"Recorded safe arrival on {Spec(source).Name}->{Spec(destination).Name}; " +
            $"escort demand decayed to {demand}.");
    }

    private void StepP2Protection()
    {
        if (State.P2ProtectionPostings is not { Count: > 0 } postings) return;
        foreach (var posting in postings)
        {
            if (!posting.Active) continue;
            if (State.Tick >= posting.ExpiresTick)
            {
                if (At(posting.Destination).Port is { } dest && At(posting.Source).Port is { } src && dest.Funds >= posting.Bounty)
                {
                    dest.Funds -= posting.Bounty;
                    src.Funds = checked(src.Funds + posting.Bounty);
                }
                posting.Active = false;
                posting.ClosedTick = State.Tick;
                posting.Note = "Protection posting expired unused; bounty escrow returned to source port.";
                continue;
            }
            if (P2LaneDemand(posting.Source, posting.Destination) <= 0 && State.Tick > posting.CreatedTick + 5L * TicksPerSecond &&
                State.P2LaneEvents?.Any(e => e.Source == posting.Source && e.Destination == posting.Destination &&
                    e.Cause == P2LaneCause.Safe && e.Tick >= posting.CreatedTick) == true)
            {
                if (At(posting.Destination).Port is { } dest && At(posting.Source).Port is { } src && dest.Funds >= posting.Bounty)
                {
                    dest.Funds -= posting.Bounty;
                    src.Funds = checked(src.Funds + posting.Bounty);
                }
                posting.Active = false;
                posting.ClosedTick = State.Tick;
                posting.Note = "Escort demand decayed after safe arrivals; posting closed and bounty returned.";
            }
        }
    }

    // ---------- step and validation ----------

    public void StepPhaseTwoSystems()
    {
        if (State.Tick == 0 || State.Tick - State.P2LastReliefScanTick >= 5L * TicksPerSecond)
        {
            State.P2LastReliefScanTick = State.Tick;
            P2ScanReliefOffers();
        }
        StepP2Obligations();
        StepP2RivalRelief();
        if (State.Tick - State.P2LastTemplateScanTick >= TicksPerSecond || State.Tick == 0)
        {
            State.P2LastTemplateScanTick = State.Tick;
            P2RefreshTemplates();
        }
        StepP2Qualifications();
        StepP2Directives();
        StepP2RepeatAgreements();
        StepP2Protection();
    }

    public static bool ValidPhaseTwoSystems(CampaignState state)
    {
        if (state.NextP2Id < 0) return false;
        if (state.P2LastReliefScanTick < 0 || state.P2LastReliefScanTick > state.Tick) return false;
        if (state.P2LastFactId < 0) return false;
        if (state.P2InsuranceReserve < 0) return false;
        if (state.P2Obligations is { } obligations)
        {
            if (obligations.Count > ReliefHistoryLimit) return false;
            foreach (var o in obligations)
                if (o is null || o.Id <= 0 || o.Id > state.NextP2Id || !Valid(o.Beneficiary) || !Enum.IsDefined(o.Material) ||
                    !Enum.IsDefined(o.Sponsor) || !Enum.IsDefined(o.Payer) || !Enum.IsDefined(o.Status) ||
                    !Enum.IsDefined(o.ReleaseCause) || o.Units is < 1 or > 100 || o.UnitsReserved < 0 || o.UnitsFilled < 0 ||
                    o.RivalUnits < 0 || o.UnitsReserved + o.UnitsFilled + o.RivalUnits > o.Units ||
                    o.RewardPerUnit is < 1 or > 100 || o.HeldCredits < 0 || o.CancellationPerUnit is < 0 or > 50 ||
                    o.Revision < 1 || o.CreatedTick < 0 || o.CreatedTick > state.Tick ||
                    o.DeadlineTick < o.CreatedTick || o.ClosedTick < 0 || o.ClosedTick > state.Tick ||
                    o.CauseKey.Length > 80 || o.Evidence is { Length: > 160 } || o.ReleaseNote is { Length: > 200 } ||
                    o.Status is not (P2ObligationStatus.Open or P2ObligationStatus.Accepted or P2ObligationStatus.Guaranteed) && o.HeldCredits != 0)
                    return false;
            if (obligations.Select(o => o.Id).Distinct().Count() != obligations.Count) return false;
        }
        if (state.P2RivalReliefs is { } rival)
        {
            if (rival.Count > 64) return false;
            foreach (var r in rival)
                if (r is null || r.Id <= 0 || r.Id > state.NextP2Id || r.ObligationId <= 0 || r.Carrier.Value <= 0 ||
                    !Valid(r.Supplier) || !Valid(r.Destination) || !Enum.IsDefined(r.Material) || !Enum.IsDefined(r.Banner) ||
                    !Enum.IsDefined(r.Phase) || r.Units is < 1 or > 100 || r.Cost < 0 ||
                    r.DispatchedTick < 0 || r.DispatchedTick > state.Tick || r.LastStepTick < 0 || r.LastStepTick > state.Tick ||
                    r.Note is { Length: > 160 })
                    return false;
        }
        if (state.P2Templates is { } templates)
        {
            if (templates.Count > 32) return false;
            foreach (var t in templates)
                if (t is null || t.Id <= 0 || t.Id > state.NextP2Id || !Enum.IsDefined(t.Template) || !Enum.IsDefined(t.Status) ||
                    !Enum.IsDefined(t.Payer) || !Enum.IsDefined(t.Sponsor) || !Valid(t.Sector) ||
                    t.FundingRequired < 0 || t.Reward < 0 || t.HeldCredits < 0 || t.Revision < 1 ||
                    t.CreatedTick < 0 || t.CreatedTick > state.Tick || t.DeadlineTick < t.CreatedTick ||
                    t.ClosedTick < 0 || t.ClosedTick > state.Tick || t.DeclinedTick < 0 || t.DeclinedTick > state.Tick ||
                    t.Objective.Length > 200 || t.Evidence.Length > 200 || t.CompletionTest.Length > 200 ||
                    t.Consequences.Length > 240 || t.Recommendation.Length > 200 || t.EligibilityBlocker is { Length: > 240 } ||
                    t.RefusalReasons is { Length: > 240 } ||
                    t.Status is not (P2TemplateStatus.Active or P2TemplateStatus.Unmet or P2TemplateStatus.Unfunded or P2TemplateStatus.Impossible) && t.HeldCredits != 0)
                    return false;
            if (templates.Select(t => t.Id).Distinct().Count() != templates.Count) return false;
        }
        if (state.P2Qualifications is { } quals)
        {
            if (quals.Count > 16) return false;
            foreach (var q in quals)
                if (q is null || !Enum.IsDefined(q.Branch) || !Enum.IsDefined(q.Status) ||
                    q.GrantedTick < 0 || q.GrantedTick > state.Tick || q.ExpiresTick < q.GrantedTick ||
                    q.SuspendedTick < 0 || q.SuspendedTick > state.Tick || q.CureUntilTick < 0 ||
                    q.CureUntilTick > state.Tick + PrivilegeCureTicks || q.PremiumPercent is < 0 or > 20 ||
                    q.Evidence is { Length: > 200 } || q.Responsibility is { Length: > 200 } || q.Blocker is { Length: > 200 } ||
                    quals.Count(x => x.Branch == q.Branch) > 1)
                    return false;
        }
        if (state.P2Directives is { } directives &&
            (directives.Count > 64 || directives.Any(d => d is null || d.Id <= 0 || d.Id > state.NextP2Id ||
                !Enum.IsDefined(d.Kind) || !Valid(d.Sector) || d.Tick < 0 || d.Tick > state.Tick ||
                d.Cost < 0 || d.Detail.Length > 240 || directives.Select(x => x.Id).Distinct().Count() != directives.Count)))
            return false;
        if (state.P2Overclocks is { } ocs &&
            (ocs.Count > 16 || ocs.Any(r => r is null || r.Id <= 0 || r.Id > state.NextP2Id || !Valid(r.Sector) ||
                r.StartTick < 0 || r.StartTick > state.Tick || r.EndTick < r.StartTick || r.WorkPerSecond is < 0 or > 100 ||
                r.Wear is < 0 or > 100 || r.LoyaltyPenalty is < 0 or > 50 || r.Note is { Length: > 160 })))
            return false;
        if (state.P2Mobilizations is { } mobs &&
            (mobs.Count > 16 || mobs.Any(r => r is null || r.Id <= 0 || r.Id > state.NextP2Id || r.StartTick < 0 ||
                r.StartTick > state.Tick || r.EndTick < r.StartTick || r.BonusWorkPerSecond is < 0 or > 100 ||
                r.CrewFillLimit is < 0 or > 20 || r.CrewFilled < 0 || r.CrewFilled > r.CrewFillLimit ||
                r.RefusedCount < 0 || r.Note is { Length: > 200 } ||
                r.Displaced is { Count: > 8 } || r.Displaced?.Any(d => d is null || !Valid(d.Sector) || d.WorkTarget < 1 ||
                    d.Work < 0 || d.Work > d.WorkTarget || !Enum.IsDefined(d.Hull) || !Enum.IsDefined(d.Buyer)) == true)))
            return false;
        if (state.P2ReserveReleases is { } releases &&
            (releases.Count > 32 || releases.Any(r => r is null || r.Id <= 0 || r.Id > state.NextP2Id || !Valid(r.Origin) ||
                !Enum.IsDefined(r.Material) || r.Units is < 1 or > 24 || r.UnitsDrawn < 0 || r.UnitsDrawn > r.Units ||
                r.StartTick < 0 || r.StartTick > state.Tick || r.EndTick < r.StartTick ||
                r.ClosedTick < 0 || r.ClosedTick > state.Tick || r.Note is { Length: > 200 })))
            return false;
        if (state.P2Procurements is { } procs &&
            (procs.Count > 32 || procs.Any(o => o is null || o.Id <= 0 || o.Id > state.NextP2Id || !Valid(o.Sector) ||
                !Enum.IsDefined(o.Material) || o.Units is < 1 or > 100 || o.UnitsFilled < 0 || o.UnitsFilled > o.Units ||
                o.Missing < 0 || o.Missing > 100 || o.LimitPrice <= 0 || o.CapPercent is < 0 or > 100 ||
                o.HeldCredits < 0 || o.CreatedTick < 0 || o.CreatedTick > state.Tick || o.ExpiryTick < o.CreatedTick ||
                o.ClosedTick < 0 || o.ClosedTick > state.Tick || o.Note is { Length: > 240 })))
            return false;
        if (state.P2EvacuationRequests is { } evacReq &&
            (evacReq.Count > 32 || evacReq.Any(r => r is null || !Valid(r.Source) || !Valid(r.Destination) ||
                r.Source == r.Destination || r.Passengers is < 1 or > 200 || r.RegisteredTick < 0 || r.RegisteredTick > state.Tick)))
            return false;
        if (state.P2Evacuations is { } evacs &&
            (evacs.Count > 32 || evacs.Any(r => r is null || r.Id <= 0 || r.Id > state.NextP2Id || !Valid(r.Source) ||
                !Valid(r.Destination) || r.Passengers is < 1 or > 200 || r.Carrier.Value <= 0 || r.Cost < 0 ||
                r.StartTick < 0 || r.StartTick > state.Tick || r.ArrivalTick < r.StartTick || r.Note is { Length: > 200 })))
            return false;
        if (state.P2RefugeReliefs is { } reliefs &&
            (reliefs.Count > 16 || reliefs.Any(r => r is null || r.Id <= 0 || r.Id > state.NextP2Id || !Valid(r.Sector) ||
                !Valid(r.Refuge) || !Enum.IsDefined(r.Kind) || r.EpisodeKey.Length > 48 || r.Funding < 0 ||
                r.SealedUnits is < 0 or > 10 || r.CreatedTick < 0 || r.CreatedTick > state.Tick ||
                r.CompleteTick < r.CreatedTick || r.ClosedTick < 0 || r.ClosedTick > state.Tick ||
                r.Note is { Length: > 240 })))
            return false;
        if (state.P2RepeatAgreements is { } agreements)
        {
            if (agreements.Count > 32) return false;
            foreach (var a in agreements)
                if (a is null || a.Id <= 0 || a.Id > state.NextP2Id || !Valid(a.Supplier) || !Valid(a.Destination) ||
                    a.Supplier == a.Destination || !Enum.IsDefined(a.Material) || a.TrancheUnits is < 1 or > 24 ||
                    a.PricePerUnit is < 1 or > 250 || a.PriceCap is < 0 or > 250 || a.FrequencyTicks <= 0 ||
                    a.GraceTicks < 0 || a.PeriodsTotal is < 1 or > 12 || a.PeriodsScheduled < 0 ||
                    a.PeriodsScheduled > a.PeriodsTotal || a.MinimumReserve is < 0 or > 100 || a.Collateral is < 0 or > 500 ||
                    a.TerminationPenalty < 0 || a.BudgetCap < 0 || a.BudgetSpent < 0 || a.BudgetSpent > a.BudgetCap ||
                    a.CreatedTick < 0 || a.CreatedTick > state.Tick || a.ClosedTick < 0 || a.ClosedTick > state.Tick ||
                    a.Note is { Length: > 280 })
                    return false;
            if (agreements.Select(a => a.Id).Distinct().Count() != agreements.Count) return false;
        }
        if (state.P2RepeatTranches is { } tranches)
        {
            if (tranches.Count > 128) return false;
            foreach (var t in tranches)
                if (t is null || t.Id <= 0 || t.Id > state.NextP2Id || t.AgreementId <= 0 || t.Period < 1 ||
                    !Valid(t.Supplier) || !Valid(t.Destination) || !Enum.IsDefined(t.Material) ||
                    t.Units is < 1 or > 24 || t.UnitsFilled < 0 || t.UnitsFilled > t.Units || t.UnitPrice <= 0 ||
                    t.HeldCredits < 0 || t.BookedTick < 0 || t.BookedTick > state.Tick || t.DeadlineTick < t.BookedTick ||
                    t.EtaTick < 0 || t.ClosedTick < 0 || t.ClosedTick > state.Tick || !Enum.IsDefined(t.Status) ||
                    t.Carrier is { Value: <= 0 } || t.Note is { Length: > 240 } ||
                    t.Status is P2TrancheStatus.Delivered && t.HeldCredits != 0)
                    return false;
            if (tranches.Select(t => t.Id).Distinct().Count() != tranches.Count) return false;
        }
        if (state.P2UsedShipments is { } used && (used.Count > 256 || used.Any(p => string.IsNullOrEmpty(p.Key) || p.Value <= 0)))
            return false;
        if (state.P2Reports is { } reports)
        {
            if (reports.Count > 256) return false;
            foreach (var r in reports)
                if (r is null || r.Id <= 0 || r.Id > state.NextP2Id || !Enum.IsDefined(r.Kind) || !Valid(r.Sector) ||
                    r.Author.Length > 80 || r.Method.Length > 32 || r.ObservedValue.Length > 300 ||
                    r.InferredValue.Length > 300 || r.Subject.Length > 200 || r.Confidence is < 0 or > 100 ||
                    r.Uncertainty is < 0 or > 100 || r.Version <= 0 || r.Tick < 0 || r.Tick > state.Tick ||
                    r.ObservedTick < 0 || r.ObservedTick > state.Tick + 1 || r.FreshnessTicks <= 0 || r.BasePrice <= 0 ||
                    r.PermittedBuyers is null || r.SoldBuyers is null || r.RightsBasis.Length > 120 ||
                    r.PermittedBuyers.Any(b => b < 0 || b >= 4) || r.SoldBuyers.Any(b => !r.PermittedBuyers.Contains(b)) ||
                    r.ActedBuyers?.Any(b => !r.SoldBuyers.Contains(b)) == true ||
                    r.Exclusive && r.SoldBuyers.Count > 1)
                    return false;
            if (reports.Select(r => r.Id).Distinct().Count() != reports.Count) return false;
        }
        if (state.P2LaneEvents is { } lanes)
        {
            if (lanes.Count > P2LaneEventCapacity) return false;
            foreach (var e in lanes)
                if (e is null || e.Id <= 0 || e.Id > state.NextP2Id || !Valid(e.Source) || !Valid(e.Destination) ||
                    e.Source == e.Destination || !Enum.IsDefined(e.Cause) || e.Tick < 0 || e.Tick > state.Tick ||
                    e.CargoValue < 0 || e.ShipmentKey is { Length: > 80 })
                    return false;
        }
        if (state.P2ProtectionPostings is { } posts)
        {
            if (posts.Count > 32) return false;
            foreach (var p in posts)
                if (p is null || p.Id <= 0 || p.Id > state.NextP2Id || !Valid(p.Source) || !Valid(p.Destination) ||
                    p.Source == p.Destination || p.Bounty is < 1 or > 500 || !Enum.IsDefined(p.FundedBy) ||
                    p.CreatedTick < 0 || p.CreatedTick > state.Tick || p.ExpiresTick < p.CreatedTick ||
                    p.CoveragePercent is < 0 or > 100 || p.FulfilledTick < 0 || p.FulfilledTick > state.Tick ||
                    p.ClosedTick < 0 || p.ClosedTick > state.Tick || p.Note is { Length: > 200 } ||
                    p.Fulfilled && p.Active)
                    return false;
        }
        if (state.P2Policies is { } policies)
        {
            if (policies.Count > 128) return false;
            foreach (var p in policies)
                if (p is null || p.Id <= 0 || p.Id > state.NextP2Id || p.Ship.Value <= 0 || p.Freight.Value <= 0 ||
                    !Enum.IsDefined(p.Beneficiary) || !Enum.IsDefined(p.ManifestMaterial) ||
                    p.ManifestUnits is < 1 or > 100 || p.DeclaredValue is < 1 or > 3000 ||
                    p.Ceiling != p.DeclaredValue || p.Premium < 0 || p.Deductible < 0 || p.Deductible >= p.DeclaredValue && p.DeclaredValue > 1 ||
                    p.Cover == P2CoverCause.None || (p.Cover & ~(P2CoverCause.Theft | P2CoverCause.HullLoss |
                        P2CoverCause.LateDelivery | P2CoverCause.BlockedDeparture)) != 0 ||
                    p.BoundTick < 0 || p.BoundTick > state.Tick || p.Paid < 0 || p.Recovered < 0 ||
                    p.Recovered > p.Paid || p.CoveragePercent is < 0 or > 100 || p.RouteLossPercent is < 0 or > 100 ||
                    p.LossKey is { Length: > 80 } || p.Note is { Length: > 240 })
                    return false;
            if (policies.Select(p => p.Id).Distinct().Count() != policies.Count) return false;
        }
        if (state.P2UsedLossKeys is { } lossKeys &&
            (lossKeys.Count > 256 || lossKeys.Any(p => string.IsNullOrEmpty(p.Key) || p.Key.Length > 80 || p.Value < 0)))
            return false;
        if (state.P2Episodes is { } episodes && (episodes.Count > 128 || episodes.Any(p => p.Key.Length > 96 || p.Value < 0)))
            return false;
        if (state.P2SupplierDeliveries is { } stats &&
            (stats.Count > 64 || stats.Any(p => !Valid(new SectorId(p.Key)) || p.Value < 0)))
            return false;
        return true;
    }

    public ActionResult ExecutePhaseTwoCommand(Command command) => command switch
    {
        P2AcceptObligationCommand c => P2AcceptObligation(c.ObligationId, c.Revision, c.Units, c.QuotedTick, c.Carrier),
        P2CancelObligationCommand c => P2CancelObligation(c.ObligationId),
        P2MarkGuaranteedLoadedCommand c => P2MarkGuaranteedLoaded(c.ObligationId, c.Carrier),
        P2SponsorChangeCourseCommand c => P2SponsorChangeCourse(c.ObligationId),
        P2DispatchRivalReliefCommand c => P2DispatchRivalRelief(c.ObligationId, c.Rival),
        P2ReportDamagedStockCommand c => P2ReportDamagedStock(c.Sector, c.Material, c.Units),
        P2AcceptTemplateCommand c => P2AcceptTemplate(c.TemplateId, c.Revision),
        P2DeclineTemplateCommand c => P2DeclineTemplate(c.TemplateId),
        P2SettleTemplateCommand c => P2SettleTemplate(c.TemplateId, c.Solver),
        P2RivalResolveTemplateCommand c => P2RivalResolveTemplate(c.TemplateId),
        P2ClaimBranchQualificationCommand c => P2ClaimBranchQualification(c.Branch),
        P2DeclineBranchQualificationCommand c => P2DeclineBranchQualification(c.Branch),
        P2ExitBranchQualificationCommand c => P2ExitBranchQualification(c.Branch),
        P2CureBranchQualificationCommand c => P2CureBranchQualification(c.Branch),
        P2OfferPremiumTemplateCommand c => P2OfferPremiumTemplate(c.Branch, c.Sector),
        P2DeclinePremiumOfferCommand c => P2DeclinePremiumOffer(c.Branch),
        P2IssueOverclockCommand c => P2IssueOverclock(c.Sector),
        P2IssueDeepScanCommand c => P2IssueDeepScan(c.Sector),
        P2IssueMobilizationCommand c => P2IssueMobilization(),
        P2ReleaseStrategicReserveCommand c => P2ReleaseStrategicReserve(c.Sector, c.Material, c.Units, c.Seconds),
        P2DrawReserveCommand c => P2DrawReserve(c.ReleaseId, c.Destination, c.Units),
        P2PlaceProcurementCommand c => P2PlaceProcurement(c.Sector, c.Material, c.Units, c.PremiumCapPercent),
        P2RegisterEvacueesCommand c => P2RegisterEvacuees(c.Source, c.Destination, c.Passengers),
        P2IssueEvacuationCommand c => P2IssueEvacuation(c.Source, c.Destination),
        P2ClaimRefugeReliefCommand c => P2ClaimRefugeRelief(c.Sector, c.Kind),
        P2SignRepeatAgreementCommand c => P2SignRepeatAgreement(c.Supplier, c.Destination, c.Material, c.Units,
            c.PricePerUnit, c.Periods, c.PeriodSeconds, c.GraceSeconds, c.Collateral, c.MinReserve, c.PriceCap, c.TrancheBudget),
        P2QueueRepeatTrancheCommand c => P2QueueRepeatTranche(c.AgreementId),
        P2SetRepeatBudgetCommand c => P2SetRepeatBudget(c.AgreementId, c.TotalBudget),
        P2DeclineRepeatAgreementCommand c => P2DeclineRepeatAgreement(c.AgreementId),
        P2DispatchRepeatTrancheCommand c => P2DispatchRepeatTranche(c.TrancheId, c.Carrier),
        P2InterruptLaneCommand c => P2InterruptLane(c.Source, c.Destination),
        P2AssignReplacementCarrierCommand c => P2AssignReplacementCarrier(c.TrancheId, c.Carrier),
        P2AssignSubstituteSourceCommand c => P2AssignSubstituteSource(c.TrancheId, c.Supplier),
        P2DeliverTrancheByShipmentCommand c => P2DeliverTrancheByShipment(c.TrancheId, c.ShipmentKey),
        P2TerminateRepeatAgreementCommand c => P2TerminateRepeatAgreement(c.AgreementId, c.Reason),
        P2PublishReportCommand c => P2PublishReport(c.Kind, c.Sector, c.Material, c.Exclusive, c.Buyer),
        P2SellReportCommand c => P2SellReport(c.ReportId, c.Buyer),
        P2ActOnReportCommand c => P2ActOnReport(c.ReportId, c.Buyer),
        P2RecordLaneEventCommand c => P2RecordLaneEvent(c.Source, c.Destination, c.Cause, c.CargoValue, c.Escorted, c.ShipmentKey),
        P2FundProtectionCommand c => P2FundProtection(c.Source, c.Destination),
        P2FulfillProtectionCommand c => P2FulfillProtection(c.PostingId, c.Carrier),
        P2BindPolicyCommand c => P2BindPolicy(c.ShipId, c.DeclaredValue, c.Cover),
        P2ReportLossCommand c => P2ReportLoss(c.ShipId, c.Cause, c.LossValue, c.SalvageValue, c.ShipmentKey),
        P2RecoverPropertyCommand c => P2RecoverProperty(c.PolicyId, c.Value),
        P2VoluntaryDisposalCommand c => P2VoluntaryDisposal(c.ShipId),
        P2CompleteSafeManifestArrivalCommand c => P2CompleteSafeManifestArrival(c.ShipId),
        P2RecordSafeArrivalCommand c => P2RecordSafeArrival(c.Source, c.Destination, c.ShipmentKey),
        _ => ActionResult.Reject("Unknown phase 2 instruction.")
    };
}

public sealed record P2AcceptObligationCommand(int ObligationId, int Revision, int Units, long QuotedTick, ShipId? Carrier = null) : Command;
public sealed record P2CancelObligationCommand(int ObligationId) : Command;
public sealed record P2MarkGuaranteedLoadedCommand(int ObligationId, ShipId Carrier) : Command;
public sealed record P2SponsorChangeCourseCommand(int ObligationId) : Command;
public sealed record P2DispatchRivalReliefCommand(int ObligationId, Banner? Rival = null) : Command;
public sealed record P2ReportDamagedStockCommand(SectorId Sector, Material Material, int Units) : Command;
public sealed record P2AcceptTemplateCommand(int TemplateId, int Revision) : Command;
public sealed record P2DeclineTemplateCommand(int TemplateId) : Command;
public sealed record P2SettleTemplateCommand(int TemplateId, string Solver = "Freehold") : Command;
public sealed record P2RivalResolveTemplateCommand(int TemplateId) : Command;
public sealed record P2ClaimBranchQualificationCommand(Branch Branch) : Command;
public sealed record P2DeclineBranchQualificationCommand(Branch Branch) : Command;
public sealed record P2ExitBranchQualificationCommand(Branch Branch) : Command;
public sealed record P2CureBranchQualificationCommand(Branch Branch) : Command;
public sealed record P2OfferPremiumTemplateCommand(Branch Branch, SectorId? Sector = null) : Command;
public sealed record P2DeclinePremiumOfferCommand(Branch Branch) : Command;
public sealed record P2IssueOverclockCommand(SectorId Sector) : Command;
public sealed record P2IssueDeepScanCommand(SectorId Sector) : Command;
public sealed record P2IssueMobilizationCommand : Command;
public sealed record P2ReleaseStrategicReserveCommand(SectorId Sector, Material Material, int Units, int Seconds) : Command;
public sealed record P2DrawReserveCommand(int ReleaseId, SectorId Destination, int Units) : Command;
public sealed record P2PlaceProcurementCommand(SectorId Sector, Material Material, int Units, int PremiumCapPercent) : Command;
public sealed record P2RegisterEvacueesCommand(SectorId Source, SectorId Destination, int Passengers) : Command;
public sealed record P2IssueEvacuationCommand(SectorId Source, SectorId Destination) : Command;
public sealed record P2ClaimRefugeReliefCommand(SectorId Sector, P2RefugeKind Kind = P2RefugeKind.SealedRecovery) : Command;
public sealed record P2SignRepeatAgreementCommand(SectorId Supplier, SectorId Destination, Material Material, int Units,
    int PricePerUnit, int Periods, int PeriodSeconds, int GraceSeconds, int Collateral = 0, int MinReserve = 0,
    int PriceCap = 0, int TrancheBudget = 0) : Command;
public sealed record P2QueueRepeatTrancheCommand(int AgreementId) : Command;
public sealed record P2SetRepeatBudgetCommand(int AgreementId, int TotalBudget) : Command;
public sealed record P2DeclineRepeatAgreementCommand(int AgreementId) : Command;
public sealed record P2DispatchRepeatTrancheCommand(int TrancheId, ShipId Carrier) : Command;
public sealed record P2InterruptLaneCommand(SectorId Source, SectorId Destination) : Command;
public sealed record P2AssignReplacementCarrierCommand(int TrancheId, ShipId Carrier) : Command;
public sealed record P2AssignSubstituteSourceCommand(int TrancheId, SectorId Supplier) : Command;
public sealed record P2DeliverTrancheByShipmentCommand(int TrancheId, string ShipmentKey) : Command;
public sealed record P2TerminateRepeatAgreementCommand(int AgreementId, string Reason = "terminated") : Command;
public sealed record P2PublishReportCommand(P2ReportKind Kind, SectorId Sector, Material? Material = null,
    bool Exclusive = false, Banner? Buyer = null) : Command;
public sealed record P2SellReportCommand(int ReportId, Banner Buyer) : Command;
public sealed record P2ActOnReportCommand(int ReportId, Banner Buyer) : Command;
public sealed record P2RecordLaneEventCommand(SectorId Source, SectorId Destination, P2LaneCause Cause, int CargoValue,
    bool Escorted = false, string ShipmentKey = "") : Command;
public sealed record P2FundProtectionCommand(SectorId Source, SectorId Destination) : Command;
public sealed record P2FulfillProtectionCommand(int PostingId, ShipId Carrier) : Command;
public sealed record P2BindPolicyCommand(ShipId ShipId, int DeclaredValue, P2CoverCause Cover) : Command;
public sealed record P2ReportLossCommand(ShipId ShipId, P2CoverCause Cause, int LossValue, int SalvageValue,
    string ShipmentKey) : Command;
public sealed record P2RecoverPropertyCommand(int PolicyId, int Value) : Command;
public sealed record P2VoluntaryDisposalCommand(ShipId ShipId) : Command;
public sealed record P2CompleteSafeManifestArrivalCommand(ShipId ShipId) : Command;
public sealed record P2RecordSafeArrivalCommand(SectorId Source, SectorId Destination, string ShipmentKey = "") : Command;

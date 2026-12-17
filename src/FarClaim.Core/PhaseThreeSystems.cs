using System.Text.Json.Serialization;

namespace FarClaim.Core;

// Phase 3 completion systems. These partials keep the original DiscoverySystems, Rivals,
// FrontierFounding and TransportEdges files untouched; callers (or later wiring) invoke the
// public methods below or StepPhaseThreeSystems from the campaign step.


public sealed partial class CampaignState
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int NextRivalSiteClaimId { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<RivalSiteClaim>? RivalSiteClaims { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int NextTechnologyLicenseId { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<TechnologyLicense>? TechnologyLicenses { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int NextLicensedProductionOrderId { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<LicensedProductionOrder>? LicensedProductionOrders { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int NextRecoveredSampleId { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<RecoveredTechnologySample>? RecoveredSamples { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int NextEvidenceId { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<TechnologyEvidence>? TechnologyEvidence { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<TechnologyEvidenceUse>? TechnologyEvidenceUses { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int NextHullRecoveryId { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<HullRecoveryOrder>? HullRecoveryOrders { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<BeaconShortcut>? BeaconShortcuts { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int NextVolatileRecoveryId { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<VolatileSiteRecovery>? VolatileSiteRecoveries { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<DistressSurvivorRecord>? DistressSurvivors { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<SiteLabRecord>? SiteLabs { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<IceOutpostDelivery>? IceOutpostDeliveries { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int NextArtifactClaimId { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<ArtifactRecoveryClaim>? ArtifactRecoveryClaims { get; set; }
}



public enum RivalClaimTerms { Exclusive, Joint, Arbitration, Concession, Contest }
public enum RivalClaimStatus { Reserved, Travelling, Working, Returning, Completed, Withdrawn, Failed, Arbitrated, Contested, Conceded }
public enum RivalSiteResponse { Join, SellExclusive, Arbitration, Concession, Withdraw, Contest }

public sealed class RivalSiteClaim
{
    public int Id { get; set; }
    public int SiteId { get; set; }
    public Banner Banner { get; set; }
    public SiteAction Action { get; set; }
    public RivalClaimTerms Terms { get; set; }
    public RivalClaimStatus Status { get; set; }
    public ShipId Ship { get; set; }
    public SectorId Home { get; set; }
    public int HeldCredits { get; set; }
    public int Price { get; set; }
    public int CommittedUnits { get; set; }
    public int Hops { get; set; }
    public long ReservedAt { get; set; }
    public long TravelStartTick { get; set; }
    public long ArriveTick { get; set; }
    public long WorkDoneTick { get; set; }
    public long ReturnDoneTick { get; set; }
    public long CompletedTick { get; set; }
    public bool Refunded { get; set; }
    public bool JointApproved { get; set; }
    public bool ConcessionExpired { get; set; }
    public long ConcessionEndTick { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public Banner? PriorOwner { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Note { get; set; }
}

public readonly record struct RivalExpeditionQuote(int Cost, int TravelSeconds, int WorkSeconds, ShipId? Ship, int Hops, string? Blocker);
public readonly record struct RivalExpeditionWarning(int ClaimId, Banner Banner, int SiteId, RivalClaimStatus Status,
    int SecondsToNextStep, string? Note);

public sealed record DeployRivalExpedition(int SiteId, Banner Banner, SiteAction Action,
    RivalClaimTerms Terms = RivalClaimTerms.Exclusive, ShipId? Ship = null) : Command
{
    public override ActionResult ValidateShape() =>
        DomainGuard.IsDefined(Banner) ? WellFormed : ActionResult.Reject(DomainGuard.UnknownMember(nameof(Banner), (int)Banner));
}

public sealed record RespondRivalSiteClaim(int ClaimId, RivalSiteResponse Response) : Command
{
    public override ActionResult ValidateShape() =>
        Enum.IsDefined(Response) ? WellFormed : ActionResult.Reject("Unknown response.");
}

public sealed record WithdrawRivalSiteClaim(int ClaimId) : Command;


public sealed partial class Campaign
{
    public const int RivalExpeditionIntelThreshold = 20;
    public const int RivalExpeditionReserveSeconds = 2;
    public const int RivalExpeditionWorkSeconds = 10;
    public const int RivalExpeditionConcessionSeconds = 90;
    private const int RivalExpeditionWaitLimitSeconds = 45;
    private const int RivalExpeditionContestUnits = 2;

    public IReadOnlyList<RivalSiteClaim> RivalSiteClaims => State.RivalSiteClaims ?? [];

    public RivalSiteClaim? FindRivalSiteClaim(int id) => State.RivalSiteClaims?.Find(claim => claim.Id == id);

    private static bool RivalSiteActionValid(DiscoveryKind kind, SiteAction action) => kind switch
    {
        DiscoveryKind.DerelictHulk => action is SiteAction.Strip or SiteAction.Tow or SiteAction.Study or SiteAction.Concession,
        DiscoveryKind.VolatileVein => action is SiteAction.Careful or SiteAction.Rush or SiteAction.Concession,
        DiscoveryKind.PrecursorVault => action is SiteAction.Share or SiteAction.Study or SiteAction.Stabilize,
        DiscoveryKind.SignalCache => action is SiteAction.Decode or SiteAction.Investigate or SiteAction.Evade,
        DiscoveryKind.AbandonedStation => action is SiteAction.Dismantle or SiteAction.Restore or SiteAction.RefitLab,
        DiscoveryKind.IceField => action is SiteAction.Map or SiteAction.Outpost,
        DiscoveryKind.NavigationBeacon => action is SiteAction.Survey or SiteAction.License,
        DiscoveryKind.DistressSignal => action is SiteAction.Scout or SiteAction.Recover or SiteAction.Escort or SiteAction.Evade,
        _ => false
    };

    private static bool ActiveRivalClaim(RivalSiteClaim claim) =>
        claim.Status is RivalClaimStatus.Reserved or RivalClaimStatus.Travelling or RivalClaimStatus.Working or RivalClaimStatus.Returning;

    private bool ClaimReservesShip(ShipId ship) =>
        State.RivalSiteClaims?.Any(claim => claim.Ship == ship && ActiveRivalClaim(claim)) == true;

    private bool HasActiveTreatyWith(Banner banner) =>
        State.Treaties?.Any(treaty => treaty is { Active: true, Breached: false, Counterparty: var counterparty } &&
            counterparty == banner && State.Tick < treaty.EndTick) == true;

    public RivalExpeditionQuote QuoteRivalExpedition(int siteId, Banner banner, SiteAction action, RivalClaimTerms terms, ShipId? ship = null)
    {
        if (FindSite(siteId) is not { } site)
            return new(0, 0, 0, null, 0, "Select a discovery site.");
        if (banner == Banner.Freehold || !DomainGuard.IsDefined(banner))
            return new(0, 0, 0, null, 0, "Choose a foreign house.");
        if ((int)banner > (State.Config?.RivalCount ?? 3))
            return new(0, 0, 0, null, 0, "That house is not active on this chart.");
        if (!Enum.IsDefined(terms))
            return new(0, 0, 0, null, 0, "Choose valid expedition terms.");
        if (terms == RivalClaimTerms.Contest && State.Config?.PeacefulSandbox == true)
            return new(0, 0, 0, null, 0, "Declared contests are disabled in a peaceful campaign.");
        if (site.Status is DiscoveryStatus.Exhausted or DiscoveryStatus.Transferred ||
            site.Status == DiscoveryStatus.Abandoned && site.Remaining <= 0)
            return new(0, 0, 0, null, 0, "The site has already been closed or sold.");
        if (!RivalSiteActionValid(site.Kind, action))
            return new(0, 0, 0, null, 0, $"{action} is not a valid outcome for {site.Kind}.");
        if (Between(Banner.Freehold, banner) == Relation.War)
            return new(0, 0, 0, null, 0, $"{Catalog.Faction(banner).Name} is at war and cannot file a legal claim.");
        if (terms == RivalClaimTerms.Arbitration && !HasActiveTreatyWith(banner))
            return new(0, 0, 0, null, 0, "Arbitration requires an active treaty with that house.");
        if (terms is RivalClaimTerms.Exclusive or RivalClaimTerms.Concession &&
            State.RivalSiteClaims?.Any(claim => claim.SiteId == site.Id && ActiveRivalClaim(claim)) == true)
            return new(0, 0, 0, null, 0, "Another expedition already holds or contests this site.");
        var cost = RivalExpeditionCost(site.Remaining);
        if (Of(banner).Credits < cost)
            return new(cost, 0, 0, null, 0, $"{Catalog.Faction(banner).Name} cannot fund the {cost} cr expedition.");
        if (FindRivalExpeditionShip(banner, site.Sector, ship, out var hops, out var blocker) is not { } vessel)
            return new(cost, 0, 0, null, 0, blocker);
        var travel = Math.Max(1, hops) * RouteHopSeconds;
        return new(cost, travel, RivalExpeditionWorkSeconds, vessel.Id, hops, null);
    }

    private static int RivalExpeditionCost(int remaining) => 70 + Math.Max(0, remaining) * 8;

    private Ship? FindRivalExpeditionShip(Banner banner, SectorId target, ShipId? requested, out int hops, out string? blocker)
    {
        hops = 0;
        blocker = null;
        Ship? best = null;
        var bestHops = int.MaxValue;
        foreach (var ship in State.Ships)
        {
            if (requested is { } wanted && ship.Id != wanted) continue;
            if (!ship.Alive || ship.Banner != banner || ship.TransitSeconds != 0 || ship.Crew < ship.RequiredCrew ||
                ship.Freight is not null || ship.Shipment is not null || ship.Withdrawal is not null ||
                ship.Order.Duty == Duty.Found || ClaimReservesShip(ship.Id)) continue;
            if (!FindLane(ship.Sector, target, banner, false, out _, out var candidateHops)) continue;
            if (ship.Fuel < Math.Max(1, candidateHops)) continue;
            if (candidateHops < bestHops || candidateHops == bestHops && best is not null && ship.Id.Value < best.Id.Value)
            {
                best = ship;
                bestHops = candidateHops;
            }
        }
        if (best is null)
        {
            blocker = requested is { } id && Find(id) is { } named && named.Banner == banner
                ? "The named ship is unavailable, under-crewed, lacks fuel or is already deployed."
                : $"{Catalog.Faction(banner).Name} has no available specialist ship for this expedition.";
            return null;
        }
        hops = bestHops;
        return best;
    }

    public ActionResult DeployRivalExpedition(DeployRivalExpedition command)
    {
        var quote = QuoteRivalExpedition(command.SiteId, command.Banner, command.Action, command.Terms, command.Ship);
        if (quote.Blocker is { } blocker) return ActionResult.Reject(blocker);
        var site = FindSite(command.SiteId)!;
        var ship = Find(command.Ship ?? quote.Ship!.Value)!;
        var faction = Of(command.Banner);
        faction.Credits -= quote.Cost;
        RecordEconomy(EconomyEntryKind.FactionActivity, site.Sector, command.Banner,
            EconomyAccount.Faction, EconomyAccount.Escrow, quote.Cost);
        var now = State.Tick;
        var travelTicks = Math.Max(1, quote.Hops) * RouteHopSeconds * TicksPerSecond;
        var reserveTicks = RivalExpeditionReserveSeconds * TicksPerSecond;
        var workTicks = RivalExpeditionWorkSeconds * TicksPerSecond;
        var claim = new RivalSiteClaim
        {
            Id = ++State.NextRivalSiteClaimId, SiteId = site.Id, Banner = command.Banner, Action = command.Action,
            Terms = command.Terms, Status = RivalClaimStatus.Reserved, Ship = ship.Id, Home = ship.Sector,
            HeldCredits = quote.Cost, Price = quote.Cost,
            CommittedUnits = Math.Min(RivalExpeditionContestUnits, Math.Max(1, site.Remaining)), Hops = quote.Hops,
            ReservedAt = now, TravelStartTick = now + reserveTicks,
            ArriveTick = now + reserveTicks + travelTicks, WorkDoneTick = now + reserveTicks + travelTicks + workTicks,
            ReturnDoneTick = now + reserveTicks + travelTicks + workTicks + travelTicks
        };
        (State.RivalSiteClaims ??= []).Add(claim);
        ship.Status = "Rival expedition reserved";
        ship.Voyage = Voyage.Waiting;
        ship.Docked = false;
        EmitFact(SettlementFactKind.AgreementChanged, $"rival-claim:{claim.Id}", $"rival-claim:{claim.Id}:reserved:{State.Tick}",
            actor: command.Banner.ToString(), receiver: site.Sector.Value.ToString(), beneficiary: command.Banner,
            quantity: claim.CommittedUnits, cost: quote.Cost,
            detail: $"site={site.Id};terms={claim.Terms};action={claim.Action};ship={ship.Id.Value}");
        Report($"{Catalog.Faction(command.Banner).Name} expedition {claim.Id} reserved site {site.Id}.", NoticeKind.Info);
        return ActionResult.Accept($"Expedition {claim.Id}: {Catalog.Faction(command.Banner).Name} reserved {command.Action} " +
            $"at site {site.Id} with ship {ship.Name} ({quote.Cost} cr held, travel {quote.TravelSeconds}s, work {quote.WorkSeconds}s).");
    }

    public IReadOnlyList<RivalExpeditionWarning> RivalExpeditionWarnings()
    {
        if (State.RivalSiteClaims is not { Count: > 0 } claims) return [];
        var warnings = new List<RivalExpeditionWarning>();
        foreach (var claim in claims)
        {
            if (!ActiveRivalClaim(claim)) continue;
            if (GetBannerIntel(claim.Banner) < RivalExpeditionIntelThreshold) continue;
            var next = claim.Status switch
            {
                RivalClaimStatus.Reserved => claim.TravelStartTick,
                RivalClaimStatus.Travelling => claim.ArriveTick,
                RivalClaimStatus.Working => claim.WorkDoneTick,
                _ => claim.ReturnDoneTick
            };
            var seconds = (int)Math.Clamp(Math.Ceiling((next - State.Tick) / (double)TicksPerSecond), 0, int.MaxValue);
            warnings.Add(new(claim.Id, claim.Banner, claim.SiteId, claim.Status, seconds, claim.Note));
        }
        return warnings;
    }

    private ActionResult RespondJoin(RivalSiteClaim claim, DiscoverySite site)
    {
        if (claim.Terms == RivalClaimTerms.Arbitration)
            return ActionResult.Reject("Arbitrated claims cannot be converted into joint work.");
        claim.Terms = RivalClaimTerms.Joint;
        claim.JointApproved = true;
        claim.Note = "Joint excavation approved";
        if (site.RightsOwner is null) site.RightsOwner = Banner.Freehold;
        EmitFact(SettlementFactKind.AgreementChanged, $"rival-claim:{claim.Id}", $"rival-claim:{claim.Id}:joint:{State.Tick}",
            actor: Banner.Freehold.ToString(), receiver: claim.Banner.ToString(), beneficiary: Banner.Freehold,
            quantity: 1, detail: $"site={site.Id};claim={claim.Id}");
        return ActionResult.Accept($"Joint excavation approved with {Catalog.Faction(claim.Banner).Name} at site {site.Id}; " +
            $"the site keeps one owner and both parties share the finite yield.");
    }

    private ActionResult RespondSellExclusive(RivalSiteClaim claim, DiscoverySite site)
    {
        if (site.Status is DiscoveryStatus.Exhausted or DiscoveryStatus.Abandoned or DiscoveryStatus.Transferred)
            return ActionResult.Reject("The site is no longer available to sell.");
        if (State.Factions.FirstOrDefault(f => f.Banner == claim.Banner) is not { } buyer)
            return ActionResult.Reject("Buyer cannot fund this acquisition.");
        var price = 45 + site.Remaining * 12;
        if (buyer.Credits < price)
            return ActionResult.Reject($"Buyer cannot fund the {price} cr exclusive purchase.");
        if (Between(Banner.Freehold, claim.Banner) == Relation.War)
            return ActionResult.Reject("Cannot sell coordinates to a house at war.");
        var home = Of(Banner.Freehold);
        if ((long)home.Credits + price > int.MaxValue)
            return ActionResult.Reject("Treasury limit reached.");
        buyer.Credits -= price;
        home.Credits += price;
        RecordEconomy(EconomyEntryKind.FactionActivity, site.Sector, Banner.Freehold,
            EconomyAccount.Faction, EconomyAccount.Faction, price);
        site.RightsOwner = claim.Banner;
        site.Status = DiscoveryStatus.Transferred;
        site.Reserved = 0;
        site.ReservedAction = claim.Action;
        claim.Status = RivalClaimStatus.Completed;
        claim.CompletedTick = State.Tick;
        claim.Note = "Exclusive purchase concluded";
        ConsumeClaimEscrow(claim);
        SendClaimShipHome(claim);
        EmitFact(SettlementFactKind.OwnershipChanged, $"site:{site.Id}", $"site:{site.Id}:sold:{claim.Banner}:{State.Tick}",
            actor: Banner.Freehold.ToString(), receiver: site.Sector.Value.ToString(), beneficiary: claim.Banner,
            quantity: site.Remaining, cost: price, detail: $"claim={claim.Id};terms=exclusive_sale");
        return ActionResult.Accept($"Exclusive rights to site {site.Id} sold to {Catalog.Faction(claim.Banner).Name} for {price} cr; one owner recorded.");
    }

    private ActionResult RespondArbitration(RivalSiteClaim claim, DiscoverySite site)
    {
        if (!HasActiveTreatyWith(claim.Banner))
            return ActionResult.Reject("Arbitration requires an active treaty with that house.");
        RefundClaimEscrow(claim, "Arbitrated under treaty");
        claim.Status = RivalClaimStatus.Arbitrated;
        claim.CompletedTick = State.Tick;
        claim.Note = "Treaty arbitration";
        if (site.RightsOwner is null) site.RightsOwner = Banner.Freehold;
        SendClaimShipHome(claim);
        EmitFact(SettlementFactKind.AgreementChanged, $"rival-claim:{claim.Id}", $"rival-claim:{claim.Id}:arbitrated:{State.Tick}",
            actor: claim.Banner.ToString(), receiver: site.Sector.Value.ToString(), beneficiary: Banner.Freehold,
            quantity: 1, cost: claim.Price, detail: $"site={site.Id};owner={site.RightsOwner}");
        return ActionResult.Accept($"Treaty arbitration closed claim {claim.Id}: site {site.Id} remains with its existing owner; " +
            "the escrow was returned and no hostility was declared.");
    }

    private ActionResult RespondConcession(RivalSiteClaim claim, DiscoverySite site)
    {
        if (site.Status is DiscoveryStatus.Exhausted or DiscoveryStatus.Abandoned or DiscoveryStatus.Transferred)
            return ActionResult.Reject("The site is no longer available for a concession.");
        if (site.RightsOwner is { } owner && owner != Banner.Freehold && owner != claim.Banner)
            return ActionResult.Reject("Another house already owns the site rights.");
        claim.PriorOwner = site.RightsOwner;
        claim.Terms = RivalClaimTerms.Concession;
        claim.JointApproved = true;
        claim.ConcessionExpired = false;
        claim.ConcessionEndTick = State.Tick + RivalExpeditionConcessionSeconds * (long)TicksPerSecond;
        site.RightsOwner = claim.Banner;
        claim.Note = $"Time-limited concession until tick {claim.ConcessionEndTick}";
        EmitFact(SettlementFactKind.AgreementChanged, $"rival-claim:{claim.Id}", $"rival-claim:{claim.Id}:concession:{State.Tick}",
            actor: Banner.Freehold.ToString(), receiver: claim.Banner.ToString(), beneficiary: claim.Banner,
            quantity: 1, detail: $"site={site.Id};until={claim.ConcessionEndTick}");
        return ActionResult.Accept($"Granted {Catalog.Faction(claim.Banner).Name} a time-limited concession at site {site.Id} " +
            $"for {RivalExpeditionConcessionSeconds}s; rights revert to the prior owner afterwards.");
    }

    private ActionResult RespondWithdrawReservation(RivalSiteClaim claim, DiscoverySite site)
    {
        if (site.Status != DiscoveryStatus.Reserved || site.ReservedAction is null)
            return ActionResult.Reject("No Freehold reservation is competing at this site.");
        site.Status = DiscoveryStatus.Verified;
        site.Reserved = 0;
        site.ReservedAction = null;
        site.RightsOwner = null;
        claim.Note = "Freehold withdrew its competing reservation";
        EmitFact(SettlementFactKind.ClaimChanged, $"site:{site.Id}", $"site:{site.Id}:withdraw:{State.Tick}",
            actor: Banner.Freehold.ToString(), receiver: site.Sector.Value.ToString(), beneficiary: claim.Banner,
            quantity: 1, detail: $"claim={claim.Id}");
        return ActionResult.Accept($"Withdrew the Freehold reservation at site {site.Id}; claim {claim.Id} may proceed.");
    }

    private ActionResult RespondContest(RivalSiteClaim claim, DiscoverySite site)
    {
        if (site.Remaining <= 0) return ActionResult.Reject("No finite contents remain to contest.");
        claim.Terms = RivalClaimTerms.Contest;
        claim.CommittedUnits = Math.Max(claim.CommittedUnits, 1);
        claim.Note = "Declared contest";
        EmitFact(SettlementFactKind.ClaimChanged, $"rival-claim:{claim.Id}", $"rival-claim:{claim.Id}:contest:{State.Tick}",
            actor: claim.Banner.ToString(), receiver: site.Sector.Value.ToString(), beneficiary: claim.Banner,
            quantity: claim.CommittedUnits, detail: $"site={site.Id};freehold_committed={site.Reserved}");
        return ActionResult.Accept($"Declared a contest for site {site.Id}: {Catalog.Faction(claim.Banner).Name} committed " +
            $"{claim.CommittedUnits} units against Freehold's {site.Reserved}. The committed work and stable claim IDs decide one winner.");
    }

    public ActionResult RespondRivalSiteClaim(RespondRivalSiteClaim command)
    {
        if (FindRivalSiteClaim(command.ClaimId) is not { } claim) return ActionResult.Reject("Select a rival expedition claim.");
        if (!ActiveRivalClaim(claim) && claim.Status != RivalClaimStatus.Contested) return ActionResult.Reject("The claim is already closed.");
        if (FindSite(claim.SiteId) is not { } site) return ActionResult.Reject("The claimed site no longer exists.");
        return command.Response switch
        {
            RivalSiteResponse.Join => RespondJoin(claim, site),
            RivalSiteResponse.SellExclusive => RespondSellExclusive(claim, site),
            RivalSiteResponse.Arbitration => RespondArbitration(claim, site),
            RivalSiteResponse.Concession => RespondConcession(claim, site),
            RivalSiteResponse.Withdraw => RespondWithdrawReservation(claim, site),
            RivalSiteResponse.Contest => RespondContest(claim, site),
            _ => ActionResult.Reject("Unknown site claim response.")
        };
    }

    public ActionResult WithdrawRivalSiteClaim(WithdrawRivalSiteClaim command)
    {
        if (FindRivalSiteClaim(command.ClaimId) is not { } claim) return ActionResult.Reject("Select a rival expedition claim.");
        if (!ActiveRivalClaim(claim)) return ActionResult.Reject("The claim is already closed.");
        var site = FindSite(claim.SiteId);
        RefundClaimEscrow(claim, "Claim withdrawn");
        if (site is not null && site.RightsOwner == claim.Banner && site.Status != DiscoveryStatus.Transferred)
            site.RightsOwner = claim.PriorOwner;
        claim.Status = RivalClaimStatus.Withdrawn;
        claim.CompletedTick = State.Tick;
        claim.Note = "Withdrawn; escrow returned";
        SendClaimShipHome(claim);
        EmitFact(SettlementFactKind.AgreementChanged, $"rival-claim:{claim.Id}", $"rival-claim:{claim.Id}:withdrawn:{State.Tick}",
            actor: claim.Banner.ToString(), receiver: (site?.Sector ?? claim.Home).Value.ToString(), beneficiary: claim.Banner,
            quantity: 1, cost: claim.Price, detail: $"site={claim.SiteId};refunded={claim.Refunded}");
        return ActionResult.Accept($"Claim {claim.Id} withdrawn by {Catalog.Faction(claim.Banner).Name}; escrow returned once and the site can be claimed again.");
    }

    private void RefundClaimEscrow(RivalSiteClaim claim, string reason)
    {
        if (claim.HeldCredits <= 0 || claim.Refunded) return;
        var amount = claim.HeldCredits;
        claim.HeldCredits = 0;
        claim.Refunded = true;
        var faction = Of(claim.Banner);
        faction.Credits = (int)Math.Min(int.MaxValue, (long)faction.Credits + amount);
        RecordEconomy(EconomyEntryKind.FactionActivity, claim.Home, claim.Banner,
            EconomyAccount.Escrow, EconomyAccount.Faction, amount);
        claim.Note = reason;
    }

    private void ConsumeClaimEscrow(RivalSiteClaim claim)
    {
        if (claim.HeldCredits <= 0) return;
        var amount = claim.HeldCredits;
        claim.HeldCredits = 0;
        RecordEconomy(EconomyEntryKind.FactionActivity, claim.Home, claim.Banner,
            EconomyAccount.Escrow, EconomyAccount.Consumed, amount);
    }

    private void SendClaimShipHome(RivalSiteClaim claim)
    {
        if (Find(claim.Ship) is not { } ship || !ship.Alive) return;
        if (ship.Sector != claim.Home)
        {
            ship.Sector = claim.Home;
            ship.Next = claim.Home;
            ship.Position = new System.Numerics.Vector2(120, 0);
        }
        ship.Velocity = default;
        ship.Voyage = Voyage.Idle;
        ship.Status = claim.Status == RivalClaimStatus.Failed ? "Expedition returned" : "Standing by";
    }

    private void FailRivalClaim(RivalSiteClaim claim, string reason)
    {
        if (!ActiveRivalClaim(claim)) return;
        claim.Status = RivalClaimStatus.Failed;
        claim.CompletedTick = State.Tick;
        claim.Note = reason;
        RefundClaimEscrow(claim, reason);
        SendClaimShipHome(claim);
        EmitFact(SettlementFactKind.AgreementChanged, $"rival-claim:{claim.Id}", $"rival-claim:{claim.Id}:failed:{State.Tick}",
            actor: claim.Banner.ToString(), receiver: claim.SiteId.ToString(), beneficiary: claim.Banner,
            quantity: 1, cost: claim.Price, detail: $"site={claim.SiteId};reason={reason}");
    }

    private bool RivalContestWon(RivalSiteClaim claim, DiscoverySite site)
    {
        // Committed work decides first; stable IDs (site ID for Freehold, claim ID for rivals)
        // break ties. Freehold wins an exact tie because its site ID predates every claim.
        var freeholdCommitted = site.Status == DiscoveryStatus.Reserved && site.ReservedAction is not null ? site.Reserved : 0;
        var bestUnits = freeholdCommitted;
        var bestId = site.Id;
        RivalSiteClaim? bestClaim = null;
        var contenders = new List<RivalSiteClaim>();
        if (State.RivalSiteClaims is { } all)
            foreach (var other in all)
                if (other.SiteId == site.Id && other.Terms == RivalClaimTerms.Contest &&
                    (other.Id == claim.Id || ActiveRivalClaim(other)))
                    contenders.Add(other);
        contenders.Sort((a, b) => a.Id.CompareTo(b.Id));
        foreach (var other in contenders)
        {
            var beats = other.CommittedUnits > bestUnits ||
                other.CommittedUnits == bestUnits &&
                (bestClaim is null ? other.Id < bestId : other.Id < bestClaim.Id);
            if (!beats) continue;
            bestUnits = other.CommittedUnits;
            bestId = other.Id;
            bestClaim = other;
        }
        return bestClaim?.Id == claim.Id;
    }

    private void StepRivalSiteClaims()
    {
        if (State.RivalSiteClaims is not { Count: > 0 } claims) return;
        foreach (var claim in claims.ToList())
        {
            var site = FindSite(claim.SiteId);
            if (claim.Terms == RivalClaimTerms.Concession && claim.ConcessionEndTick > 0 &&
                State.Tick >= claim.ConcessionEndTick && !claim.ConcessionExpired && claim.Status is RivalClaimStatus.Returning or RivalClaimStatus.Completed)
            {
                claim.ConcessionExpired = true;
                if (site is not null && site.RightsOwner == claim.Banner && site.Status != DiscoveryStatus.Transferred)
                    site.RightsOwner = claim.PriorOwner;
                claim.Note = "Concession expired; rights returned";
            }
            if (!ActiveRivalClaim(claim)) continue;

            var ship = Find(claim.Ship);
            if (site is null)
            {
                FailRivalClaim(claim, "The claimed site no longer exists");
                continue;
            }
            if (ship is null || !ship.Alive)
            {
                FailRivalClaim(claim, "Expedition ship was lost or intercepted");
                continue;
            }
            if (claim.Status == RivalClaimStatus.Reserved && State.Tick >= claim.TravelStartTick)
            {
                if (claim.Terms == RivalClaimTerms.Joint && !claim.JointApproved)
                {
                    if (State.Tick >= claim.TravelStartTick + RivalExpeditionWaitLimitSeconds * (long)TicksPerSecond)
                        FailRivalClaim(claim, "Joint consent was not granted in time");
                    continue;
                }
                if (claim.Terms is RivalClaimTerms.Exclusive or RivalClaimTerms.Concession &&
                    site.Status == DiscoveryStatus.Reserved && site.ReservedAction is not null && site.RightsOwner != claim.Banner)
                {
                    if (State.Tick >= claim.TravelStartTick + RivalExpeditionWaitLimitSeconds * (long)TicksPerSecond)
                        FailRivalClaim(claim, "The site was not cleared for the expedition");
                    continue;
                }
                if (claim.Terms == RivalClaimTerms.Arbitration)
                {
                    if (!HasActiveTreatyWith(claim.Banner))
                    {
                        FailRivalClaim(claim, "Treaty arbitration was no longer available");
                        continue;
                    }
                    RefundClaimEscrow(claim, "Arbitrated under treaty");
                    claim.Status = RivalClaimStatus.Arbitrated;
                    claim.CompletedTick = State.Tick;
                    if (site.RightsOwner is null) site.RightsOwner = Banner.Freehold;
                    SendClaimShipHome(claim);
                    EmitFact(SettlementFactKind.AgreementChanged, $"rival-claim:{claim.Id}", $"rival-claim:{claim.Id}:arbitrated:{State.Tick}",
                        actor: claim.Banner.ToString(), receiver: site.Sector.Value.ToString(), beneficiary: Banner.Freehold,
                        quantity: 1, cost: claim.Price, detail: $"site={site.Id};owner={site.RightsOwner}");
                    continue;
                }
                var fuelCost = Math.Min(ship.Fuel, Math.Max(1, claim.Hops));
                ship.Fuel -= fuelCost;
                claim.Status = RivalClaimStatus.Travelling;
                ship.Status = $"Expedition en route to {Catalog.Sector(site.Sector).Name}";
            }

            if (claim.Status == RivalClaimStatus.Travelling && State.Tick >= claim.ArriveTick)
            {
                ship.Sector = site.Sector;
                ship.Next = site.Sector;
                ship.Position = new System.Numerics.Vector2(120, 0);
                ship.Velocity = default;
                claim.Status = RivalClaimStatus.Working;
                ship.Status = $"Working rival claim {claim.Id}";
            }

            if (claim.Status == RivalClaimStatus.Working && State.Tick >= claim.WorkDoneTick)
            {
                if (site.Status is DiscoveryStatus.Exhausted or DiscoveryStatus.Transferred ||
                    site.Remaining <= 0 || site.Status == DiscoveryStatus.Abandoned && site.Remaining <= 0)
                {
                    FailRivalClaim(claim, "The site closed before the expedition could work it");
                    continue;
                }
                if (claim.Terms == RivalClaimTerms.Joint && !claim.JointApproved)
                {
                    FailRivalClaim(claim, "Joint consent was withdrawn");
                    continue;
                }
                var won = true;
                if (claim.Terms == RivalClaimTerms.Contest) won = RivalContestWon(claim, site);
                if (!won)
                {
                    FailRivalClaim(claim, "Committed work or stable claim order awarded the contest to another claimant");
                    continue;
                }
                if (claim.Terms == RivalClaimTerms.Exclusive)
                {
                    if (site.RightsOwner is { } owner && owner != claim.Banner)
                    {
                        FailRivalClaim(claim, "Another owner already holds the site");
                        continue;
                    }
                    site.RightsOwner = claim.Banner;
                    site.Status = DiscoveryStatus.Transferred;
                    site.Reserved = 0;
                    site.ReservedAction = claim.Action;
                }
                else if (claim.Terms == RivalClaimTerms.Contest)
                {
                    site.RightsOwner = claim.Banner;
                    site.Status = DiscoveryStatus.Transferred;
                    site.Reserved = 0;
                    site.ReservedAction = claim.Action;
                }
                else if (claim.Terms == RivalClaimTerms.Joint)
                {
                    if (site.Status == DiscoveryStatus.Abandoned) site.Status = DiscoveryStatus.Verified;
                    site.RightsOwner ??= Banner.Freehold;
                    var consumed = Math.Min(1, site.Remaining);
                    site.Remaining = Math.Max(0, site.Remaining - consumed);
                    if (site.Remaining == 0)
                    {
                        site.Status = DiscoveryStatus.Exhausted;
                        site.Reserved = 0;
                    }
                }
                else if (claim.Terms == RivalClaimTerms.Concession)
                {
                    if (site.Status == DiscoveryStatus.Abandoned) site.Status = DiscoveryStatus.Verified;
                    site.RightsOwner = claim.Banner;
                    if (claim.ConcessionEndTick == 0)
                        claim.ConcessionEndTick = State.Tick + RivalExpeditionConcessionSeconds * (long)TicksPerSecond;
                }
                ConsumeClaimEscrow(claim);
                claim.Status = RivalClaimStatus.Returning;
                claim.ReturnDoneTick = State.Tick + Math.Max(1, claim.Hops) * RouteHopSeconds * (long)TicksPerSecond;
                claim.Note = "Work concluded; returning";
                EmitFact(claim.Terms is RivalClaimTerms.Exclusive or RivalClaimTerms.Contest
                        ? SettlementFactKind.OwnershipChanged : SettlementFactKind.DiscoveryVerified,
                    claim.Terms is RivalClaimTerms.Exclusive or RivalClaimTerms.Contest ? $"site:{site.Id}" : $"rival-claim:{claim.Id}",
                    $"rival-claim:{claim.Id}:worked:{State.Tick}",
                    actor: claim.Banner.ToString(), receiver: site.Sector.Value.ToString(), beneficiary: claim.Banner,
                    quantity: 1, cost: claim.Price, detail: $"site={site.Id};terms={claim.Terms};action={claim.Action};owner={site.RightsOwner}");
            }

            if (claim.Status == RivalClaimStatus.Returning && State.Tick >= claim.ReturnDoneTick)
            {
                SendClaimShipHome(claim);
                claim.Status = RivalClaimStatus.Completed;
                claim.CompletedTick = State.Tick;
                claim.Note = "Expedition returned";
            }
        }
    }

}

public enum LicenseAsset { Module, Hull }
public enum TechnologyLicenseOrigin { Purchased, RecoveredSample }

public sealed record FactionTechnologyEmphasis(Banner Banner, string Doctrine, TechnologyField PrimaryField,
    Hull FocusHull, Module FocusModule, string Benefit, string TradeOff, string DomesticSubstitute, int LicenseDiscountPercent);

public readonly record struct TechnologyLicenseQuote(int Fee, int ListFee, int DiscountPercent, int Runs,
    int DurationSeconds, Banner Licensor, string Emphasis, string? Blocker);

public sealed class TechnologyLicense
{
    public int Id { get; set; }
    public Banner Licensor { get; set; }
    public LicenseAsset Asset { get; set; }
    public Hull Hull { get; set; }
    public Module Module { get; set; }
    public int InitialRuns { get; set; }
    public int RunsRemaining { get; set; }
    public long StartTick { get; set; }
    public long EndTick { get; set; }
    public int Fee { get; set; }
    public TechnologyLicenseOrigin Origin { get; set; }
    public bool Revoked { get; set; }
    public long RevokedTick { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Note { get; set; }
}

public sealed class LicensedProductionOrder
{
    public int Id { get; set; }
    public int LicenseId { get; set; }
    public LicenseAsset Asset { get; set; }
    public Hull Hull { get; set; }
    public Module Module { get; set; }
    public SectorId Yard { get; set; }
    public int Copies { get; set; }
    public int Fee { get; set; }
    public long OrderedTick { get; set; }
    public bool Funded { get; set; }
    public bool Delivered { get; set; }
    public bool Cancelled { get; set; }
}

public sealed record PurchaseTechnologyLicense(Banner Licensor, LicenseAsset Asset, Hull Hull, Module Module,
    int Runs, int DurationSeconds) : Command
{
    public override ActionResult ValidateShape() =>
        DomainGuard.IsDefined(Licensor) ? WellFormed : ActionResult.Reject(DomainGuard.UnknownMember(nameof(Banner), (int)Licensor));
}

public sealed record RevokeTechnologyLicense(int LicenseId) : Command;

public sealed record OrderLicensedProduction(int LicenseId, LicenseAsset Asset, Hull Hull, Module Module,
    SectorId Yard, int Copies = 1) : Command;

public sealed partial class Campaign
{
    public static FactionTechnologyEmphasis FactionTechnologyEmphasisFor(Banner banner) => banner switch
    {
        Banner.Meridian => new(Banner.Meridian, "Hauling and fabrication", TechnologyField.Refining, Hull.Hauler, Module.Smelter,
            "Hauler hulls and refinery-module licenses cost 25% less; yard batches deliver sturdy freighters.",
            "Heavy hulls burn more fuel and need longer lead times.",
            "Freehold Hauler blueprint or a locally invented hull", 25),
        Banner.Cinder => new(Banner.Cinder, "Weapons and armour", TechnologyField.Defense, Hull.Escort, Module.Coilgun,
            "Gun, armor and escort licenses cost 25% less with direct military supply.",
            "Cinder parts are power-hungry and raise heat under sustained fire.",
            "Domestic Coilgun production and escort refits", 25),
        Banner.Vesper => new(Banner.Vesper, "Surveys and navigation", TechnologyField.Sensors, Hull.Rig, Module.Echo,
            "Survey arrays and navigation hull licenses cost 25% less with chart rights.",
            "Vesper optics trade cargo capacity for precision and need rare cells.",
            "Freehold Echo/Prospection or a charted local equivalent", 25),
        _ => new(Banner.Freehold, "Freehold industry", TechnologyField.Extraction, Hull.Rig, Module.StarterBeam,
            "Domestic production and blueprint research carry no license fee.",
            "No foreign trade concessions apply.",
            "Local blueprints and recovered samples", 0)
    };

    private static bool EmphasisMatches(FactionTechnologyEmphasis emphasis, LicenseAsset asset, Hull hull, Module module) =>
        asset == LicenseAsset.Hull ? hull == emphasis.FocusHull :
        module == emphasis.FocusModule || (emphasis.Banner == Banner.Meridian && module is Module.Smelter or Module.Fractionator) ||
        (emphasis.Banner == Banner.Cinder && module is Module.Coilgun or Module.ArcLance or Module.Scattergun) ||
        (emphasis.Banner == Banner.Vesper && module is Module.Echo or Module.SurveyArray);

    public TechnologyLicenseQuote QuoteTechnologyLicense(Banner licensor, LicenseAsset asset, Hull hull, Module module,
        int runs, int durationSeconds)
    {
        if (licensor == Banner.Freehold || !DomainGuard.IsDefined(licensor))
            return new(0, 0, 0, 0, 0, licensor, "", "Choose a foreign technology house.");
        if ((int)licensor > (State.Config?.RivalCount ?? 3))
            return new(0, 0, 0, 0, 0, licensor, "", "That house is absent from this chart and cannot issue licenses.");
        if (!Enum.IsDefined(asset))
            return new(0, 0, 0, 0, 0, licensor, "", "Choose a module or hull scope.");
        if (asset == LicenseAsset.Hull ? !Enum.IsDefined(hull) : !Catalog.TryPart(module, out _))
            return new(0, 0, 0, 0, 0, licensor, "", "Choose a valid hull or module for the license.");
        if (runs is < 1 or > 20) return new(0, 0, 0, 0, 0, licensor, "", "License runs must be between 1 and 20.");
        if (durationSeconds is < 30 or > 3600)
            return new(0, 0, 0, 0, 0, licensor, "", "License duration must be between 30 and 3600 seconds.");
        if (Between(Banner.Freehold, licensor) == Relation.War || StandingWith(licensor) <= StandingEmbargo)
            return new(0, 0, 0, 0, 0, licensor, "", "That house is at war or under embargo and will not issue a license.");
        var emphasis = FactionTechnologyEmphasisFor(licensor);
        if (State.TechnologyLicenses?.Any(existing => !existing.Revoked && existing.Origin == TechnologyLicenseOrigin.Purchased &&
            existing.Licensor == licensor && existing.Asset == asset && existing.Hull == hull && existing.Module == module &&
            existing.RunsRemaining > 0 && State.Tick < existing.EndTick) == true)
            return new(0, 0, 0, 0, 0, licensor, emphasis.Doctrine, "An active license already covers that scope.");
        var listFee = asset == LicenseAsset.Hull ? 150 + (int)hull * 45 : 90 + Catalog.Part(module).Price / 4;
        var discount = EmphasisMatches(emphasis, asset, hull, module) ? emphasis.LicenseDiscountPercent : 0;
        var fee = Math.Max(1, listFee * (100 - discount) / 100);
        string? blocker = Credits < fee ? $"Technology license needs {fee} cr." : null;
        return new(fee, listFee, discount, runs, durationSeconds, licensor, emphasis.Doctrine, blocker);
    }

    public ActionResult PurchaseTechnologyLicense(PurchaseTechnologyLicense command)
    {
        var quote = QuoteTechnologyLicense(command.Licensor, command.Asset, command.Hull, command.Module, command.Runs, command.DurationSeconds);
        if (quote.Blocker is { } blocker) return ActionResult.Reject(blocker);
        Of(Banner.Freehold).Credits -= quote.Fee;
        PayCivic(EconomyEntryKind.Services, Catalog.Home, Banner.Freehold, EconomyAccount.Faction, quote.Fee);
        var license = new TechnologyLicense
        {
            Id = ++State.NextTechnologyLicenseId, Licensor = command.Licensor, Asset = command.Asset,
            Hull = command.Asset == LicenseAsset.Hull ? command.Hull : default,
            Module = command.Asset == LicenseAsset.Module ? command.Module : default,
            InitialRuns = quote.Runs, RunsRemaining = quote.Runs, StartTick = State.Tick,
            EndTick = State.Tick + quote.DurationSeconds * (long)TicksPerSecond, Fee = quote.Fee,
            Origin = TechnologyLicenseOrigin.Purchased,
            Note = $"{quote.Emphasis}; discount {quote.DiscountPercent}%"
        };
        (State.TechnologyLicenses ??= []).Add(license);
        EmitFact(SettlementFactKind.AgreementChanged, $"license:{license.Id}", $"license:{license.Id}:granted:{State.Tick}",
            actor: command.Licensor.ToString(), receiver: Catalog.Home.Value.ToString(), beneficiary: Banner.Freehold,
            quantity: license.InitialRuns, cost: license.Fee,
            detail: $"asset={license.Asset};hull={license.Hull};module={license.Module};end={license.EndTick};origin=purchased");
        return ActionResult.Accept($"Technology license {license.Id} granted by {Catalog.Faction(command.Licensor).Name}: " +
            $"{LicenseLabel(license)}, {license.InitialRuns} runs until {quote.DurationSeconds}s for {quote.Fee} cr.");
    }

    public IReadOnlyList<TechnologyLicense> TechnologyLicenses => State.TechnologyLicenses ?? [];

    public TechnologyLicense? FindTechnologyLicense(int id) => State.TechnologyLicenses?.Find(license => license.Id == id);

    private static string LicenseLabel(TechnologyLicense license) =>
        license.Asset == LicenseAsset.Hull ? $"{Catalog.Ship(license.Hull).Name} hull" : $"{Catalog.Part(license.Module).Name} module";

    public bool IsTechnologyLicenseActive(TechnologyLicense license) =>
        !license.Revoked && license.RunsRemaining > 0 && State.Tick < license.EndTick;

    private bool LicenseCovers(TechnologyLicense license, LicenseAsset asset, Hull hull, Module module) =>
        license.Asset == asset &&
        (asset == LicenseAsset.Hull ? license.Hull == hull : license.Module == module) &&
        IsTechnologyLicenseActive(license);

    public string? LicenseProductionBlocker(int licenseId, LicenseAsset asset, Hull hull, Module module, int copies = 1)
    {
        if (FindTechnologyLicense(licenseId) is not { } license) return "Select a production license.";
        if (!Enum.IsDefined(asset)) return "Choose a module or hull scope.";
        if (asset == LicenseAsset.Hull ? !Enum.IsDefined(hull) : !Catalog.TryPart(module, out _))
            return "Choose a valid hull or module.";
        if (copies < 1) return "Choose at least one copy.";
        if (license.Asset != asset || asset == LicenseAsset.Hull && license.Hull != hull ||
            asset == LicenseAsset.Module && license.Module != module)
            return "The license does not cover that specification.";
        if (license.Revoked) return "The license has been revoked; new unauthorized batches are refused.";
        if (State.Tick >= license.EndTick) return "The license has expired; renew before starting a new batch.";
        if (license.RunsRemaining < copies)
            return $"License {license.Id} has {license.RunsRemaining} runs left and this batch needs {copies}.";
        return null;
    }

    public bool LicenseProductionAuthorized(int licenseId, LicenseAsset asset, Hull hull, Module module, int copies = 1) =>
        LicenseProductionBlocker(licenseId, asset, hull, module, copies) is null;

    public bool HasAnyProductionRight(LicenseAsset asset, Hull hull, Module module) =>
        State.TechnologyLicenses?.Any(license => LicenseCovers(license, asset, hull, module)) == true;

    public string? HullProductionRightsBlocker(Hull hull)
    {
        if (!Enum.IsDefined(hull)) return "Choose a valid hull.";
        if (HullBlueprint(hull) is { IsOriginal: true }) return null;
        if (State.TechnologyLicenses?.Any(license => license.Asset == LicenseAsset.Hull && license.Hull == hull &&
            (IsTechnologyLicenseActive(license) || license.Origin == TechnologyLicenseOrigin.RecoveredSample && license.RunsRemaining > 0)) == true)
            return null;
        if (HullBlueprint(hull) is { IsOriginal: false, RunsRemaining: > 0 }) return null;
        return $"No production right for {Catalog.Ship(hull).Name}: buy a license, reverse engineer a recovered sample or recover an original blueprint.";
    }

    public ActionResult RevokeTechnologyLicense(RevokeTechnologyLicense command)
    {
        if (FindTechnologyLicense(command.LicenseId) is not { } license) return ActionResult.Reject("Select a technology license.");
        if (license.Revoked) return ActionResult.Reject("The license is already revoked.");
        license.Revoked = true;
        license.RevokedTick = State.Tick;
        license.Note = "Revoked; already funded orders remain valid and new batches are refused";
        EmitFact(SettlementFactKind.AgreementChanged, $"license:{license.Id}", $"license:{license.Id}:revoked:{State.Tick}",
            actor: license.Licensor.ToString(), receiver: Catalog.Home.Value.ToString(), beneficiary: Banner.Freehold,
            quantity: license.RunsRemaining, detail: $"asset={license.Asset};runs_left={license.RunsRemaining}");
        return ActionResult.Accept($"License {license.Id} revoked. Already funded orders are honored; new unauthorized batches are refused.");
    }

    public ActionResult OrderLicensedProduction(OrderLicensedProduction command)
    {
        if (FindTechnologyLicense(command.LicenseId) is not { } license) return ActionResult.Reject("Select a production license.");
        var blocker = LicenseProductionBlocker(command.LicenseId, command.Asset, command.Hull, command.Module, command.Copies);
        if (blocker is not null) return ActionResult.Reject(blocker);
        if (!Valid(command.Yard)) return ActionResult.Reject("Select a valid yard sector.");
        if (command.Asset == LicenseAsset.Hull)
        {
            if (command.Copies != 1)
                return ActionResult.Reject("Hull license batches run one keel at a time; queue further runs after launch.");
            var quote = QuoteHullProduction(command.Yard, command.Hull);
            if (quote.Blocker is { } hullBlocker) return ActionResult.Reject(hullBlocker);
            var result = QueueYardHull(Banner.Freehold, command.Hull, command.Yard);
            if (!result.Ok) return result;
            var project = At(command.Yard).Port?.Build;
            license.RunsRemaining--;
            var order = new LicensedProductionOrder
            {
                Id = ++State.NextLicensedProductionOrderId, LicenseId = license.Id, Asset = LicenseAsset.Hull,
                Hull = command.Hull, Yard = command.Yard, Copies = 1, Fee = project?.Price ?? Catalog.Ship(command.Hull).Price,
                OrderedTick = State.Tick, Funded = project is not null && project.Phase != YardPhase.AwaitingFunding
            };
            (State.LicensedProductionOrders ??= []).Add(order);
            EmitFact(SettlementFactKind.AgreementChanged, $"license-order:{order.Id}", $"license-order:{order.Id}:ordered:{State.Tick}",
                actor: Banner.Freehold.ToString(), receiver: command.Yard.Value.ToString(), beneficiary: Banner.Freehold,
                quantity: 1, cost: order.Fee, detail: $"license={license.Id};hull={command.Hull};funded={order.Funded};phase={project?.Phase}");
            return ActionResult.Accept($"Licensed hull order {order.Id}: {Catalog.Ship(command.Hull).Name} queued at " +
                $"{Catalog.Sector(command.Yard).Name} under license {license.Id} ({license.RunsRemaining} runs left, " +
                $"{(order.Funded ? "funded" : "awaiting funding")}).");
        }

        if (At(command.Yard).Port is not { Owner: Banner.Freehold, Integrity: > 0 } port || !port.Has(Facility.Shipyard) ||
            !Supplied(command.Yard))
            return ActionResult.Reject("Module production needs a supplied owned shipyard.");
        var part = Catalog.Part(command.Module);
        var spares = port.SpareParts?.Count ?? 0;
        if (spares + command.Copies > SparePartsCap)
            return ActionResult.Reject("The yard spare-parts pool is full.");
        var cans = new Load(Alloy: 2 * command.Copies, Cells: command.Copies);
        if (!port.Stock.Covers(cans)) return ActionResult.Reject($"Module batch needs {cans.Describe()} at the yard.");
        var labor = 15 * command.Copies;
        if (Credits < labor) return ActionResult.Reject($"Module batch needs {labor} cr labor.");
        Of(Banner.Freehold).Credits -= labor;
        port.Funds += labor;
        RecordEconomy(EconomyEntryKind.Services, command.Yard, Banner.Freehold, EconomyAccount.Faction,
            EconomyAccount.Exchange, labor);
        port.Stock -= cans;
        RecordStockFlow(port, Material.Alloy, StockPool.Depot, -cans.Alloy);
        RecordStockFlow(port, Material.Cells, StockPool.Depot, -cans.Cells);
        RecordEconomy(EconomyEntryKind.ProductMade, command.Yard, Banner.Freehold, EconomyAccount.Depot,
            EconomyAccount.Industry, material: Material.Alloy, units: cans.Alloy);
        RecordEconomy(EconomyEntryKind.ProductMade, command.Yard, Banner.Freehold, EconomyAccount.Depot,
            EconomyAccount.Industry, material: Material.Cells, units: cans.Cells);
        for (var i = 0; i < command.Copies; i++) MoveSpares(port, null, command.Module);
        license.RunsRemaining -= command.Copies;
        var moduleOrder = new LicensedProductionOrder
        {
            Id = ++State.NextLicensedProductionOrderId, LicenseId = license.Id, Asset = LicenseAsset.Module,
            Hull = command.Hull, Module = command.Module, Yard = command.Yard, Copies = command.Copies,
            Fee = part.Price, OrderedTick = State.Tick, Funded = true, Delivered = true
        };
        (State.LicensedProductionOrders ??= []).Add(moduleOrder);
        EmitFact(SettlementFactKind.YardCompleted, $"license-order:{moduleOrder.Id}", $"license-order:{moduleOrder.Id}:modules:{State.Tick}",
            actor: Banner.Freehold.ToString(), receiver: command.Yard.Value.ToString(), beneficiary: Banner.Freehold,
            quantity: command.Copies, cost: labor, detail: $"license={license.Id};module={command.Module};spares={spares + command.Copies}");
        return ActionResult.Accept($"Licensed module batch {moduleOrder.Id}: {command.Copies} × {part.Name} produced at " +
            $"{Catalog.Sector(command.Yard).Name} under license {license.Id} ({license.RunsRemaining} runs left).");
    }

    private readonly record struct HullProductionCheck(string? Blocker);
    private HullProductionCheck QuoteHullProduction(SectorId yard, Hull hull)
    {
        if (!Valid(yard) || At(yard).Port is not { Owner: Banner.Freehold } port || !port.Has(Facility.Shipyard))
            return new("Licensed hull production needs an owned shipyard.");
        if (port.Build is not null) return new("The yard is occupied by another project.");
        if (hull == Hull.Frigate && port.Level < 2 || hull == Hull.Capital && port.Level < 3)
            return new("The yard level is too low for that hull.");
        if (State.Ships.Count >= MaximumShips) return new("Fleet registry is at maximum capacity.");
        return new((string?)null);
    }

    public IReadOnlyList<LicensedProductionOrder> LicensedProductionOrders => State.LicensedProductionOrders ?? [];

    public bool IsFundedOrderHonored(int orderId)
    {
        var order = State.LicensedProductionOrders?.Find(item => item.Id == orderId);
        if (order is null || order.Cancelled) return false;
        if (order.Asset == LicenseAsset.Hull)
            return order.Funded && At(order.Yard).Port?.Build is { } build && build.Buyer == Banner.Freehold &&
                build.Hull == order.Hull;
        return order.Funded && order.Delivered;
    }

}


public sealed class RecoveredTechnologySample
{
    public int Id { get; set; }
    public LicenseAsset Asset { get; set; }
    public Hull Hull { get; set; }
    public Module Module { get; set; }
    public Banner Origin { get; set; }
    public bool Stolen { get; set; }
    public string Provenance { get; set; } = "";
    public int SourceSiteId { get; set; }
    public int Generation { get; set; }
    public int Value { get; set; }
    public long RecoveredTick { get; set; }
    public bool Consumed { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? ConsumedBy { get; set; }
    public long ConsumedTick { get; set; }
}

public sealed class TechnologyEvidence
{
    public int Id { get; set; }
    public TechnologyField Field { get; set; }
    public string Provenance { get; set; } = "";
    public SectorId Sector { get; set; }
    public int SourceSiteId { get; set; }
    public int SourceGeneration { get; set; }
    public int Units { get; set; }
    public long Tick { get; set; }
    public bool Consumed { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? ConsumedBy { get; set; }
    public long ConsumedTick { get; set; }
}

public sealed class TechnologyEvidenceUse
{
    public int ProjectId { get; set; }
    public int EvidenceId { get; set; }
    public long Tick { get; set; }
}

public readonly record struct RecoveredSampleQuote(int Cost, int Data, int Seconds, int Value, string? Blocker);

public sealed record RegisterRecoveredSample(LicenseAsset Asset, Hull Hull, Module Module, Banner Origin,
    bool Stolen, string Provenance, int SourceSiteId = 0, int Generation = 0) : Command
{
    public override ActionResult ValidateShape() =>
        DomainGuard.IsDefined(Origin) ? WellFormed : ActionResult.Reject(DomainGuard.UnknownMember(nameof(Banner), (int)Origin));
}

public sealed record ReverseEngineerSample(int SampleId, SectorId Lab) : Command;
public sealed record SellRecoveredSample(int SampleId, Banner Buyer) : Command;
public sealed record InstallRecoveredSample(int SampleId, ShipId Ship) : Command;

public sealed record RecordTechnologyEvidence(TechnologyField Field, string Provenance, SectorId Sector,
    int SourceSiteId = 0, int SourceGeneration = 0, int Units = 1) : Command
{
    public override ActionResult ValidateShape() =>
        Enum.IsDefined(Field) ? WellFormed : ActionResult.Reject("Choose a valid technology field.");
}

public sealed record StartTechnologyWithEvidence(TechnologyField Field, Hull Hull, SectorId Lab, int EvidenceId) : Command;
public sealed record RelocateLabWork(SectorId FromLab, SectorId ToLab) : Command;

public sealed partial class Campaign
{
    public const int ReverseEngineerCredits = 160;
    public const int ReverseEngineerData = 30;
    public const long LabRelocationDelayTicks = 10L * TicksPerSecond;

    public IReadOnlyList<RecoveredTechnologySample> RecoveredSamples => State.RecoveredSamples ?? [];
    public RecoveredTechnologySample? FindRecoveredSample(int id) => State.RecoveredSamples?.Find(sample => sample.Id == id);
    public IReadOnlyList<TechnologyEvidence> TechnologyEvidenceRecords => State.TechnologyEvidence ?? [];
    public TechnologyEvidence? FindTechnologyEvidence(int id) => State.TechnologyEvidence?.Find(item => item.Id == id);

    public bool IsLabOperational(SectorId lab) =>
        Valid(lab) && At(lab).Port is { Owner: Banner.Freehold, Integrity: > 0 } && Supplied(lab);

    public ActionResult RegisterRecoveredSample(RegisterRecoveredSample command)
    {
        if (command.Asset == LicenseAsset.Hull ? !Enum.IsDefined(command.Hull) : !Catalog.TryPart(command.Module, out _))
            return ActionResult.Reject("Choose a valid recovered module or hull sample.");
        if (command.Origin == Banner.Freehold || !DomainGuard.IsDefined(command.Origin))
            return ActionResult.Reject("Recovered samples must name the original foreign house.");
        var provenance = (command.Provenance ?? "").Trim();
        if (provenance.Length is < 1 or > 96)
            return ActionResult.Reject("Recovered sample provenance must be 1 to 96 characters.");
        if (State.RecoveredSamples?.Any(existing => existing.Provenance == provenance &&
            existing.Asset == command.Asset && existing.Hull == command.Hull && existing.Module == command.Module) == true)
            return ActionResult.Reject("That recovered sample has already been registered; duplicate salvage is refused.");
        var value = command.Asset == LicenseAsset.Hull ? 120 + (int)command.Hull * 25 :
            50 + Catalog.Part(command.Module).Price / 2;
        var sample = new RecoveredTechnologySample
        {
            Id = ++State.NextRecoveredSampleId, Asset = command.Asset,
            Hull = command.Asset == LicenseAsset.Hull ? command.Hull : default,
            Module = command.Asset == LicenseAsset.Module ? command.Module : default,
            Origin = command.Origin, Stolen = command.Stolen, Provenance = provenance,
            SourceSiteId = Math.Max(0, command.SourceSiteId), Generation = Math.Max(0, command.Generation),
            Value = value, RecoveredTick = State.Tick
        };
        (State.RecoveredSamples ??= []).Add(sample);
        EmitFact(SettlementFactKind.SalvageCompleted, $"sample:{sample.Id}", $"sample:{sample.Id}:recovered:{State.Tick}",
            actor: command.Origin.ToString(), receiver: sample.SourceSiteId.ToString(), beneficiary: Banner.Freehold,
            quantity: 1, detail: $"asset={sample.Asset};stolen={sample.Stolen};source={sample.Provenance}");
        return ActionResult.Accept($"Recovered sample {sample.Id} registered from {sample.Provenance} " +
            $"({(sample.Asset == LicenseAsset.Hull ? Catalog.Ship(sample.Hull).Name + " hull" : Catalog.Part(sample.Module).Name)}); " +
            "it can be researched, sold or installed exactly once.");
    }

    public RecoveredSampleQuote QuoteReverseEngineerSample(int sampleId, SectorId lab)
    {
        if (FindRecoveredSample(sampleId) is not { } sample)
            return new(0, 0, 0, 0, "Select a recovered sample.");
        if (sample.Consumed)
            return new(0, 0, 0, 0, "That sample was already consumed; duplicate reverse engineering is refused.");
        if (!IsLabOperational(lab))
            return new(0, 0, 0, 0, "Reverse engineering needs a supplied Freehold laboratory port.");
        if (Credits < ReverseEngineerCredits || (State.Governance?.OperationalData ?? 0) < ReverseEngineerData)
            return new(ReverseEngineerCredits, ReverseEngineerData, 0, 0,
                $"Reverse engineering needs {ReverseEngineerCredits} cr and {ReverseEngineerData} Operational Data.");
        return new(ReverseEngineerCredits, ReverseEngineerData, 20, sample.Value, null);
    }

    public ActionResult ReverseEngineerSample(ReverseEngineerSample command)
    {
        var quote = QuoteReverseEngineerSample(command.SampleId, command.Lab);
        if (quote.Blocker is { } blocker) return ActionResult.Reject(blocker);
        var sample = FindRecoveredSample(command.SampleId)!;
        Of(Banner.Freehold).Credits -= quote.Cost;
        PayCivic(EconomyEntryKind.Services, command.Lab, Banner.Freehold, EconomyAccount.Faction, quote.Cost);
        Governance.OperationalData -= quote.Data;
        sample.Consumed = true;
        sample.ConsumedBy = $"reverse:{sample.Id}:{State.Tick}";
        sample.ConsumedTick = State.Tick;
        var license = new TechnologyLicense
        {
            Id = ++State.NextTechnologyLicenseId, Licensor = sample.Origin, Asset = sample.Asset,
            Hull = sample.Asset == LicenseAsset.Hull ? sample.Hull : default,
            Module = sample.Asset == LicenseAsset.Module ? sample.Module : default,
            InitialRuns = sample.Asset == LicenseAsset.Hull ? 1 : 2,
            RunsRemaining = sample.Asset == LicenseAsset.Hull ? 1 : 2,
            StartTick = State.Tick, EndTick = State.Tick + 3600L * TicksPerSecond,
            Fee = 0, Origin = TechnologyLicenseOrigin.RecoveredSample,
            Note = $"Recovered sample {sample.Id} from {sample.Provenance}; stolen={sample.Stolen}"
        };
        license.RunsRemaining = license.InitialRuns;
        if (sample.Asset == LicenseAsset.Hull) GrantBlueprint(sample.Hull, isOriginal: false, runs: 1);
        (State.TechnologyLicenses ??= []).Add(license);
        if (sample.Stolen)
            AdjustStanding(sample.Origin, -6, "Reverse engineered captured technology");
        EmitFact(SettlementFactKind.DiscoveryVerified, $"sample:{sample.Id}", $"sample:{sample.Id}:reverse:{State.Tick}",
            actor: Banner.Freehold.ToString(), receiver: command.Lab.Value.ToString(), beneficiary: Banner.Freehold,
            quantity: 1, cost: quote.Cost,
            detail: $"asset={sample.Asset};origin={sample.Origin};stolen={sample.Stolen};license={license.Id}");
        return ActionResult.Accept($"Sample {sample.Id} consumed for reverse engineering: license {license.Id} " +
            $"({license.InitialRuns} runs) issued from {sample.Provenance}" +
            (sample.Stolen ? $"; {Catalog.Faction(sample.Origin).Name} recorded a technology grievance." : "."));
    }

    public ActionResult SellRecoveredSample(SellRecoveredSample command)
    {
        if (FindRecoveredSample(command.SampleId) is not { } sample)
            return ActionResult.Reject("Select a recovered sample.");
        if (sample.Consumed) return ActionResult.Reject("That sample was already consumed and cannot be sold again.");
        if (command.Buyer == Banner.Freehold || !DomainGuard.IsDefined(command.Buyer))
            return ActionResult.Reject("Choose a foreign buyer.");
        if (State.Factions.FirstOrDefault(faction => faction.Banner == command.Buyer) is not { } buyer)
            return ActionResult.Reject("Buyer is not present on this chart.");
        if (Between(Banner.Freehold, command.Buyer) == Relation.War)
            return ActionResult.Reject("Cannot sell a sample to a house at war.");
        if (buyer.Credits < sample.Value)
            return ActionResult.Reject($"Buyer cannot fund the {sample.Value} cr sample price.");
        buyer.Credits -= sample.Value;
        Of(Banner.Freehold).Credits = (int)Math.Min(int.MaxValue, (long)Of(Banner.Freehold).Credits + sample.Value);
        RecordEconomy(EconomyEntryKind.FactionActivity, Catalog.Home, command.Buyer,
            EconomyAccount.Faction, EconomyAccount.Faction, sample.Value);
        sample.Consumed = true;
        sample.ConsumedBy = $"sale:{command.Buyer}:{State.Tick}";
        sample.ConsumedTick = State.Tick;
        EmitFact(SettlementFactKind.AgreementChanged, $"sample:{sample.Id}", $"sample:{sample.Id}:sold:{command.Buyer}:{State.Tick}",
            actor: Banner.Freehold.ToString(), receiver: command.Buyer.ToString(), beneficiary: Banner.Freehold,
            quantity: 1, cost: sample.Value, detail: $"asset={sample.Asset};provenance={sample.Provenance}");
        return ActionResult.Accept($"Recovered sample {sample.Id} sold once to {Catalog.Faction(command.Buyer).Name} " +
            $"for {sample.Value} cr; research and installation rights are gone.");
    }

    public ActionResult InstallRecoveredSample(InstallRecoveredSample command)
    {
        if (FindRecoveredSample(command.SampleId) is not { } sample)
            return ActionResult.Reject("Select a recovered sample.");
        if (sample.Consumed) return ActionResult.Reject("That sample was already consumed and cannot be installed again.");
        if (sample.Asset != LicenseAsset.Module)
            return ActionResult.Reject("Only a recovered module can be installed in Workshop; hull samples are researched or sold.");
        if (Find(command.Ship) is not { Banner: Banner.Freehold, Alive: true } ship || !CanServiceAtYard(ship))
            return ActionResult.Reject("Bring the Freehold ship to an available service yard to install the recovered module.");
        if (!Fitting.TrySlotOf(sample.Module, out var slot))
            return ActionResult.Reject("The recovered module has no valid slot.");
        var part = Catalog.Part(sample.Module);
        if (slot == Slot.Plant && Catalog.Ship(ship.Hull).Slots < 8)
            return ActionResult.Reject("This hull has no processing slot.");
        var plan = ship.Fit.With(slot, sample.Module);
        if (plan.Frame.LayoutBlocker(ship.Hull, plan.HasPlant()) is { } layout) return ActionResult.Reject(layout);
        if (Catalog.Draw(plan) > Catalog.Part(plan.Core).Rating)
            return ActionResult.Reject("Fit a higher-output core first.");
        if (ship.Cargo.Total > Catalog.Ship(ship.Hull).Cargo + Catalog.Part(plan.Hold).Rating)
            return ActionResult.Reject("Unload cargo before changing the recovered module's hold.");
        var previous = ship.Fit.At(slot);
        var port = At(ship.Sector).Port!;
        ship.Fit = plan;
        ship.Shield = Math.Min(ship.Shield, ship.MaximumShield);
        if (KeepsSpares(port) && previous is { } old && Catalog.Standard.At(Catalog.Part(old).Slot) != old)
        {
            var spares = port.SpareParts ??= [];
            if (spares.Count < SparePartsCap) MoveSpares(port, null, old);
        }
        sample.Consumed = true;
        sample.ConsumedBy = $"install:{ship.Id.Value}:{State.Tick}";
        sample.ConsumedTick = State.Tick;
        EmitFact(SettlementFactKind.OwnershipChanged, $"sample:{sample.Id}", $"sample:{sample.Id}:installed:{ship.Id.Value}:{State.Tick}",
            actor: Banner.Freehold.ToString(), receiver: ship.Id.Value.ToString(), beneficiary: Banner.Freehold,
            quantity: 1, ship: ship.Id, detail: $"module={sample.Module};origin={sample.Origin};provenance={sample.Provenance}");
        return ActionResult.Accept($"Recovered {part.Name} installed on {ship.Name}; the sample is consumed and cannot be researched or sold.");
    }

    public ActionResult RecordTechnologyEvidence(RecordTechnologyEvidence command)
    {
        if (!Enum.IsDefined(command.Field)) return ActionResult.Reject("Choose a valid technology field.");
        if (!Valid(command.Sector)) return ActionResult.Reject("Choose a valid source sector.");
        var provenance = (command.Provenance ?? "").Trim();
        if (provenance.Length is < 1 or > 96)
            return ActionResult.Reject("Evidence provenance must be 1 to 96 characters.");
        if (command.Units is < 1 or > 10) return ActionResult.Reject("Evidence units must be between 1 and 10.");
        if (State.TechnologyEvidence?.Any(item => item.Provenance == provenance) == true)
            return ActionResult.Reject("That evidence provenance is already recorded; duplicate evidence is refused.");
        var evidence = new TechnologyEvidence
        {
            Id = ++State.NextEvidenceId, Field = command.Field, Provenance = provenance, Sector = command.Sector,
            SourceSiteId = Math.Max(0, command.SourceSiteId), SourceGeneration = Math.Max(0, command.SourceGeneration),
            Units = command.Units, Tick = State.Tick
        };
        (State.TechnologyEvidence ??= []).Add(evidence);
        EmitFact(SettlementFactKind.SurveyObserved, $"evidence:{evidence.Id}", $"evidence:{evidence.Id}:recorded:{State.Tick}",
            actor: Banner.Freehold.ToString(), receiver: command.Sector.Value.ToString(), beneficiary: Banner.Freehold,
            quantity: evidence.Units, detail: $"field={evidence.Field};source={evidence.Provenance};site={evidence.SourceSiteId}");
        return ActionResult.Accept($"Evidence {evidence.Id} recorded for {evidence.Field}: {evidence.Units} unit(s) from {evidence.Provenance}.");
    }

    public ActionResult ConsumeTechnologyEvidence(int evidenceId, string purpose)
    {
        if (FindTechnologyEvidence(evidenceId) is not { } evidence) return ActionResult.Reject("Select recorded evidence.");
        if (evidence.Consumed) return ActionResult.Reject("That evidence was already consumed; duplicate use is refused.");
        if (string.IsNullOrWhiteSpace(purpose) || purpose.Length > 96) return ActionResult.Reject("Name a valid evidence use.");
        evidence.Consumed = true;
        evidence.ConsumedBy = purpose;
        evidence.ConsumedTick = State.Tick;
        EmitFact(SettlementFactKind.ProjectChanged, $"evidence:{evidence.Id}", $"evidence:{evidence.Id}:consumed:{State.Tick}",
            actor: Banner.Freehold.ToString(), receiver: evidence.Sector.Value.ToString(), beneficiary: Banner.Freehold,
            quantity: evidence.Units, detail: $"field={evidence.Field};purpose={purpose};source={evidence.Provenance}");
        return ActionResult.Accept($"Evidence {evidence.Id} consumed once for {purpose} at {evidence.Sector.Value}.");
    }

    public ActionResult StartTechnologyWithEvidence(StartTechnologyWithEvidence command)
    {
        if (FindTechnologyEvidence(command.EvidenceId) is not { } evidence)
            return ActionResult.Reject("Select recorded evidence for the research project.");
        if (evidence.Consumed) return ActionResult.Reject("That evidence was already consumed.");
        if (evidence.Field != command.Field)
            return ActionResult.Reject($"Evidence {evidence.Id} covers {evidence.Field}, not {command.Field}.");
        var quote = QuoteTechnologyProject(command.Field, command.Hull, command.Lab);
        if (quote.Blocker is { } blocker) return ActionResult.Reject(blocker);
        var result = StartTechnologyAction(new StartTechnology(command.Field, command.Hull, command.Lab));
        if (!result.Ok) return result;
        var project = State.TechnologyProjects?.LastOrDefault(p => p.Active && p.Lab == command.Lab);
        evidence.Consumed = true;
        evidence.ConsumedBy = $"project:{project?.Id ?? 0}";
        evidence.ConsumedTick = State.Tick;
        if (project is not null)
            (State.TechnologyEvidenceUses ??= []).Add(new TechnologyEvidenceUse
            {
                ProjectId = project.Id, EvidenceId = evidence.Id, Tick = State.Tick
            });
        EmitFact(SettlementFactKind.ProjectChanged, $"evidence:{evidence.Id}", $"evidence:{evidence.Id}:project:{project?.Id ?? 0}:{State.Tick}",
            actor: Banner.Freehold.ToString(), receiver: command.Lab.Value.ToString(), beneficiary: Banner.Freehold,
            quantity: evidence.Units, cost: quote.Cost, detail: $"field={command.Field};hull={command.Hull};source={evidence.Provenance}");
        return ActionResult.Accept($"{command.Field} research started at {Catalog.Sector(command.Lab).Name} with evidence {evidence.Id} " +
            $"({evidence.Provenance}); provenance is retained and the sample is consumed once.");
    }

    public ActionResult RelocateLabWork(RelocateLabWork command)
    {
        if (!Valid(command.FromLab) || !Valid(command.ToLab) || command.FromLab == command.ToLab)
            return ActionResult.Reject("Choose distinct source and destination laboratory sectors.");
        if (!IsLabOperational(command.ToLab))
            return ActionResult.Reject("Destination laboratory needs a supplied owned Freehold port.");
        if (IsLabOperational(command.FromLab))
            return ActionResult.Reject("Source laboratory is still operating; relocate only after loss or loss of supply.");
        var projects = State.TechnologyProjects?.Where(p => p.Active && p.Lab == command.FromLab).ToList() ?? [];
        var evidence = State.TechnologyEvidence?.Where(e => !e.Consumed && e.Sector == command.FromLab).ToList() ?? [];
        if (projects.Count == 0 && evidence.Count == 0)
            return ActionResult.Reject("No active project or unconsumed evidence remains at the lost laboratory.");
        foreach (var project in projects)
        {
            project.Lab = command.ToLab;
            project.ReadyTick = Math.Max(project.ReadyTick, State.Tick + LabRelocationDelayTicks);
        }
        foreach (var item in evidence) item.Sector = command.ToLab;
        EmitFact(SettlementFactKind.ProjectChanged, $"lab:{command.FromLab.Value}", $"lab:{command.FromLab.Value}:relocated:{command.ToLab.Value}:{State.Tick}",
            actor: Banner.Freehold.ToString(), receiver: command.ToLab.Value.ToString(), beneficiary: Banner.Freehold,
            quantity: projects.Count + evidence.Count, detail: $"from={command.FromLab};to={command.ToLab};projects={projects.Count};evidence={evidence.Count}");
        return ActionResult.Accept($"Relocated {projects.Count} active project(s) and {evidence.Count} unconsumed evidence record(s) " +
            $"from {Catalog.Sector(command.FromLab).Name} to {Catalog.Sector(command.ToLab).Name}; " +
            "consumed evidence keeps its original lab provenance.");
    }
}



public enum HullRecoveryStatus { Reserved, TowEnRoute, Repairing, Repaired, Completed, Cancelled, Lost }

public sealed class HullRecoveryOrder
{
    public int Id { get; set; }
    public ShipId Hull { get; set; }
    public SectorId WreckSector { get; set; }
    public SectorId Slipway { get; set; }
    public ShipId TowShip { get; set; }
    public Load Parts { get; set; }
    public int CrewReserved { get; set; }
    public int Fee { get; set; }
    public int BaseValue { get; set; }
    public int RecoveryValue { get; set; }
    public int StrippedValue { get; set; }
    public int Hops { get; set; }
    public long ReservedTick { get; set; }
    public long DepartTick { get; set; }
    public long ArriveTick { get; set; }
    public long RepairReadyTick { get; set; }
    public long CompletedTick { get; set; }
    public HullRecoveryStatus Status { get; set; }
    public bool Insured { get; set; }
    public bool InsuranceReconciled { get; set; }
    public int InsurancePolicyId { get; set; }
    public bool TitleTransferred { get; set; }
    public bool TowReleased { get; set; }
    public bool PartsRefunded { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<Slot>? StrippedSlots { get; set; }
}

public readonly record struct HullRecoveryQuote(ShipId Hull, SectorId Slipway, ShipId TowShip, Load Parts, int Crew,
    int Fee, int BaseValue, int RecoveryValue, int TravelSeconds, int RepairSeconds, bool Insured, int StrippedCount,
    string? Blocker);

public sealed record ReserveHullRecovery(ShipId Hull, SectorId Slipway, ShipId? TowShip = null) : Command;
public sealed record CancelHullRecovery(int OrderId) : Command;

public sealed partial class Campaign
{
    public const int HullRecoveryCrew = 2;
    public const int HullRecoveryMinCrew = 2;

    public IReadOnlyList<HullRecoveryOrder> HullRecoveryOrders => State.HullRecoveryOrders ?? [];
    public HullRecoveryOrder? FindHullRecoveryOrder(int id) => State.HullRecoveryOrders?.Find(order => order.Id == id);

    private static bool HullRecoveryTerminal(HullRecoveryStatus status) =>
        status is HullRecoveryStatus.Completed or HullRecoveryStatus.Cancelled or HullRecoveryStatus.Lost;

    private static Load HullRecoveryParts(Hull hull) => new(Alloy: 6 + (int)hull * 3, Cells: 2 + (int)hull);

    private Ship? FindRecoveryTowShip(ShipId hull, SectorId slipway, ShipId? requested, out int hops, out string? blocker)
    {
        hops = 0;
        blocker = null;
        Ship? best = null;
        var bestHops = int.MaxValue;
        foreach (var ship in State.Ships)
        {
            if (requested is { } wanted && ship.Id != wanted) continue;
            if (!ship.Alive || ship.Banner != Banner.Freehold || ship.Id == hull || ship.Id == State.Flagship || ship.TransitSeconds != 0) continue;
            if (ship.Crew < ship.RequiredCrew || ship.Fuel < 1) continue;
            if (State.HullRecoveryOrders?.Any(order => order.TowShip == ship.Id && !HullRecoveryTerminal(order.Status)) == true) continue;
            if (!FindLane(ship.Sector, slipway, Banner.Freehold, false, out _, out var candidateHops)) continue;
            if (candidateHops > ship.Fuel) continue;
            if (candidateHops < bestHops || candidateHops == bestHops && best is not null && ship.Id.Value < best.Id.Value)
            {
                best = ship;
                bestHops = candidateHops;
            }
        }
        if (best is null)
        {
            blocker = "No available fully crewed Freehold tow ship with enough fuel.";
            return null;
        }
        hops = bestHops;
        return best;
    }

    public HullRecoveryQuote QuoteHullRecovery(ShipId hullId, SectorId slipway, ShipId? towShip = null, bool stripped = false)
    {
        if (Find(hullId) is not { } hull)
            return new(hullId, slipway, default, default, 0, 0, 0, 0, 0, 0, false, 0, "Select a damaged hull.");
        if (hull.Id == State.Flagship && hull.Alive && hull.HitPoints > hull.MaximumHull * 0.25f)
            return new(hullId, slipway, default, default, 0, 0, 0, 0, 0, 0, false, 0,
                "Escaping with a functioning flagship cannot also create a wreck.");
        if (hull.HitPoints > hull.MaximumHull * 0.25f)
            return new(hullId, slipway, default, default, 0, 0, 0, 0, 0, 0, false, 0,
                "That hull is still serviceable and cannot be registered as a wreck.");
        if (hull.TransitSeconds != 0)
            return new(hullId, slipway, default, default, 0, 0, 0, 0, 0, 0, false, 0,
                "The damaged hull must be stationary before a tow can be reserved.");
        if (State.HullRecoveryOrders?.Any(order => order.Hull == hull.Id && !HullRecoveryTerminal(order.Status)) == true)
            return new(hullId, slipway, default, default, 0, 0, 0, 0, 0, 0, false, 0,
                "That hull already has an active recovery order.");
        if (!Valid(slipway) || At(slipway).Port is not { Owner: Banner.Freehold, Integrity: > 0 } port ||
            !port.Has(Facility.Shipyard) || !Supplied(slipway))
            return new(hullId, slipway, default, default, 0, 0, 0, 0, 0, 0, false, 0,
                "Hull recovery needs a supplied owned shipyard slipway.");
        if (port.Build is not null)
            return new(hullId, slipway, default, default, 0, 0, 0, 0, 0, 0, false, 0,
                "The slipway is occupied by another yard project.");
        var parts = HullRecoveryParts(hull.Hull);
        if (!port.Stock.Covers(parts))
            return new(hullId, slipway, default, parts, HullRecoveryCrew, 0, 0, 0, 0, 0, false, 0,
                $"Hull recovery needs {parts.Describe()} at the slipway.");
        var fee = 60 + (int)hull.Hull * 15;
        if (Credits < fee)
            return new(hullId, slipway, default, parts, HullRecoveryCrew, fee, 0, 0, 0, 0, false, 0,
                $"Hull recovery tow fee needs {fee} cr.");
        if (FindRecoveryTowShip(hull.Id, slipway, towShip, out var hops, out var blocker) is not { } tow)
            return new(hullId, slipway, default, parts, HullRecoveryCrew, fee, 0, 0, 0, 0, false, 0, blocker);
        var policy = State.InsurancePolicies?.LastOrDefault(p => p.Ship == hull.Id && p.Claimed);
        var insured = policy is not null;
        var baseValue = 150 + (int)hull.Hull * 45;
        var insuredReduction = policy is null ? 0 : Math.Max(1, policy.Paid / 3);
        var strippedReduction = stripped ? 35 : 0;
        var value = Math.Max(10, baseValue - insuredReduction - strippedReduction);
        var travel = Math.Max(1, hops) * RouteHopSeconds;
        var repair = 12 + (int)hull.Hull * 3;
        return new(hullId, slipway, tow.Id, parts, HullRecoveryCrew, fee, baseValue, value, travel, repair,
            insured, stripped ? 1 : 0, null);
    }

    public ActionResult ReserveHullRecovery(ReserveHullRecovery command)
    {
        var quote = QuoteHullRecovery(command.Hull, command.Slipway, command.TowShip);
        if (quote.Blocker is { } blocker) return ActionResult.Reject(blocker);
        var hull = Find(command.Hull)!;
        var tow = Find(quote.TowShip)!;
        var port = At(command.Slipway).Port!;
        Of(Banner.Freehold).Credits -= quote.Fee;
        if ((long)port.Funds + quote.Fee > int.MaxValue) return ActionResult.Reject("The slipway treasury is full.");
        port.Funds += quote.Fee;
        RecordEconomy(EconomyEntryKind.VesselRepair, command.Slipway, Banner.Freehold, EconomyAccount.Faction,
            EconomyAccount.Exchange, quote.Fee, ship: hull.Id);
        port.Stock -= quote.Parts;
        foreach (var material in Catalog.Materials)
        {
            var units = quote.Parts[material];
            if (units <= 0) continue;
            RecordStockFlow(port, material, StockPool.Depot, -units);
            RecordEconomy(EconomyEntryKind.VesselRepair, command.Slipway, Banner.Freehold, EconomyAccount.Depot,
                EconomyAccount.YardReserve, material: material, units: units, ship: hull.Id);
        }
        var now = State.Tick;
        var travelTicks = quote.TravelSeconds * (long)TicksPerSecond;
        var repairTicks = quote.RepairSeconds * (long)TicksPerSecond;
        var order = new HullRecoveryOrder
        {
            Id = ++State.NextHullRecoveryId, Hull = hull.Id, WreckSector = hull.Sector, Slipway = command.Slipway,
            TowShip = tow.Id, Parts = quote.Parts, CrewReserved = quote.Crew, Fee = quote.Fee,
            BaseValue = quote.BaseValue, RecoveryValue = quote.RecoveryValue, Hops = 0,
            ReservedTick = now, DepartTick = now + 2L * TicksPerSecond, ArriveTick = now + 2L * TicksPerSecond + travelTicks,
            RepairReadyTick = now + 2L * TicksPerSecond + travelTicks + repairTicks,
            Status = HullRecoveryStatus.Reserved, Insured = quote.Insured,
            InsurancePolicyId = State.InsurancePolicies?.LastOrDefault(p => p.Ship == hull.Id && p.Claimed)?.Id ?? 0
        };
        (State.HullRecoveryOrders ??= []).Add(order);
        hull.Status = "Wreck awaiting tow";
        hull.Docked = false;
        hull.Voyage = Voyage.Waiting;
        hull.Crew = 0;
        tow.Status = $"Reserved for hull recovery {order.Id}";
        tow.Voyage = Voyage.Waiting;
        tow.Docked = false;
        EmitFact(SettlementFactKind.ProjectChanged, $"hull-recovery:{order.Id}", $"hull-recovery:{order.Id}:reserved:{State.Tick}",
            actor: Banner.Freehold.ToString(), receiver: command.Slipway.Value.ToString(), beneficiary: Banner.Freehold,
            quantity: quote.Crew, cost: quote.Fee, ship: hull.Id,
            detail: $"hull={hull.Hull};parts={quote.Parts.Total};tow={tow.Id.Value};value={quote.RecoveryValue};insured={quote.Insured}");
        return ActionResult.Accept($"Hull recovery order {order.Id}: tow {tow.Name}, {quote.Crew} engineering crew, " +
            $"{quote.Parts.Describe()} and slipway berth at {Catalog.Sector(command.Slipway).Name} reserved for {hull.Name} " +
            $"({quote.Fee} cr, {quote.TravelSeconds}s tow, {quote.RepairSeconds}s repair). The hull is unserviceable until repaired and crewed.");
    }

    public ActionResult CancelHullRecovery(CancelHullRecovery command)
    {
        if (FindHullRecoveryOrder(command.OrderId) is not { } order) return ActionResult.Reject("Select a hull recovery order.");
        if (HullRecoveryTerminal(order.Status)) return ActionResult.Reject("The recovery order is already closed.");
        if (order.Status is HullRecoveryStatus.Repairing or HullRecoveryStatus.Repaired)
            return ActionResult.Reject("The hull is already in the slipway; finish its repair.");
        if (Valid(order.Slipway) && At(order.Slipway).Port is { Owner: Banner.Freehold, Integrity: > 0 } port &&
            !order.PartsRefunded)
        {
            if (AvailableCapacity(order.Slipway, false) < order.Parts.Total)
                return ActionResult.Reject("The slipway depot lacks room for the returned recovery parts.");
            port.Stock += order.Parts;
            foreach (var material in Catalog.Materials)
            {
                var units = order.Parts[material];
                if (units <= 0) continue;
                RecordStockFlow(port, material, StockPool.Depot, units);
                RecordEconomy(EconomyEntryKind.VesselRepair, order.Slipway, Banner.Freehold, EconomyAccount.YardReserve,
                    EconomyAccount.Depot, material: material, units: units, ship: order.Hull);
            }
            order.PartsRefunded = true;
        }
        order.Status = HullRecoveryStatus.Cancelled;
        order.CompletedTick = State.Tick;
        ReleaseRecoveryTowShip(order, "Standing by");
        if (Find(order.Hull) is { } hull)
        {
            hull.Status = "Wrecked hull";
            hull.Voyage = Voyage.Idle;
        }
        EmitFact(SettlementFactKind.ProjectChanged, $"hull-recovery:{order.Id}", $"hull-recovery:{order.Id}:cancelled:{State.Tick}",
            actor: Banner.Freehold.ToString(), receiver: order.Slipway.Value.ToString(), beneficiary: Banner.Freehold,
            quantity: order.Parts.Total, cost: order.Fee, ship: order.Hull,
            detail: $"refunded_parts={order.PartsRefunded};fee_kept={order.Fee}");
        return ActionResult.Accept($"Hull recovery order {order.Id} cancelled; reserved parts returned once, tow released and the tow fee is not refunded.");
    }

    public ActionResult StripDamagedHull(int orderId, Slot slot)
    {
        if (FindHullRecoveryOrder(orderId) is not { } order) return ActionResult.Reject("Select a hull recovery order.");
        if (order.Status is not (HullRecoveryStatus.Reserved or HullRecoveryStatus.TowEnRoute))
            return ActionResult.Reject("Components can only be stripped before the hull reaches the slipway.");
        if (!DomainGuard.IsDefined(slot)) return ActionResult.Reject("Choose a valid slot.");
        if (Find(order.Hull) is not { } hull) return ActionResult.Reject("The damaged hull no longer exists.");
        var stripped = order.StrippedSlots ??= [];
        if (stripped.Contains(slot)) return ActionResult.Reject("That component was already stripped from this wreck.");
        var installed = hull.Fit.At(slot);
        var standard = Catalog.DefaultFit(hull.Hull).At(slot);
        if (installed is not { } part || standard is not { } replacement || part == replacement)
            return ActionResult.Reject("No upgrade component is fitted in that slot to strip.");
        if (!Valid(order.Slipway) || At(order.Slipway).Port is not { } port || !KeepsSpares(port))
            return ActionResult.Reject("Stripped parts need a Freehold service yard spare pool.");
        if ((port.SpareParts?.Count ?? 0) >= SparePartsCap)
            return ActionResult.Reject("The yard spare-parts pool is full.");
        hull.Fit = hull.Fit.With(slot, replacement);
        MoveSpares(port, null, part);
        stripped.Add(slot);
        order.StrippedValue += 35;
        order.RecoveryValue = Math.Max(10, order.RecoveryValue - 35);
        EmitFact(SettlementFactKind.SalvageCompleted, $"hull-recovery:{order.Id}", $"hull-recovery:{order.Id}:strip:{slot}:{State.Tick}",
            actor: Banner.Freehold.ToString(), receiver: order.Slipway.Value.ToString(), beneficiary: Banner.Freehold,
            quantity: 1, ship: hull.Id,
            detail: $"slot={slot};part={part};recovery_value={order.RecoveryValue}");
        return ActionResult.Accept($"Stripped {Catalog.Part(part).Name} from the wreck into {Catalog.Sector(order.Slipway).Name} spares; " +
            $"recovery value is now {order.RecoveryValue} cr.");
    }

    public bool IsHullServiceable(ShipId hullId)
    {
        if (Find(hullId) is not { } hull) return false;
        if (State.HullRecoveryOrders?.Any(order => order.Hull == hullId) == true)
        {
            var latest = State.HullRecoveryOrders.Last(order => order.Hull == hullId);
            if (latest.Status != HullRecoveryStatus.Completed) return false;
            return hull.Alive && hull.HitPoints > 0 && hull.Crew >= hull.RequiredCrew;
        }
        return hull.Alive && hull.HitPoints > hull.MaximumHull * 0.25f;
    }

    public string? HullRecoveryBlocker(ShipId hullId)
    {
        if (Find(hullId) is not { } hull) return "No such hull.";
        if (State.HullRecoveryOrders?.Any(order => order.Hull == hullId) == true)
        {
            var latest = State.HullRecoveryOrders.Last(order => order.Hull == hullId);
            if (latest.Status == HullRecoveryStatus.Repaired && hull.Crew < hull.RequiredCrew)
                return $"Hull needs {hull.RequiredCrew - hull.Crew} crew before service.";
            if (latest.Status != HullRecoveryStatus.Completed)
                return $"Hull is unserviceable while recovery {latest.Id} is {latest.Status}.";
            if (hull.Crew < hull.RequiredCrew) return $"Hull needs {hull.RequiredCrew - hull.Crew} crew before service.";
            if (!hull.Alive || hull.HitPoints <= 0) return "Hull has not been restored.";
        }
        return hull.Alive ? null : "Hull is not alive.";
    }

    private void ReleaseRecoveryTowShip(HullRecoveryOrder order, string status)
    {
        if (order.TowReleased) return;
        order.TowReleased = true;
        if (Find(order.TowShip) is not { } tow) return;
        tow.Status = status;
        tow.Voyage = Voyage.Idle;
        tow.Order = Order.StandbyAt(tow.Sector);
    }

    private void CompleteHullRecovery(HullRecoveryOrder order, Ship hull)
    {
        if (!order.TitleTransferred)
        {
            if (hull.Banner != Banner.Freehold)
            {
                var previous = hull.Banner;
                hull.Banner = Banner.Freehold;
                EmitFact(SettlementFactKind.OwnershipChanged, $"hull-recovery:{order.Id}", $"hull-recovery:{order.Id}:title:{State.Tick}",
                    actor: previous.ToString(), receiver: Banner.Freehold.ToString(), beneficiary: Banner.Freehold,
                    quantity: 1, ship: hull.Id, detail: $"hull={hull.Hull};from={previous}");
            }
            order.TitleTransferred = true;
        }
        if (order.Insured && !order.InsuranceReconciled)
        {
            var policy = State.InsurancePolicies?.LastOrDefault(p => p.Ship == hull.Id && p.Claimed);
            if (policy is null) order.InsuranceReconciled = true;
            else
            {
                var remaining = Math.Max(0, policy.Paid - policy.Recovered);
                var claw = Math.Min(remaining, Math.Max(1, order.RecoveryValue / 4));
                if (claw <= 0) order.InsuranceReconciled = true;
                else
                {
                    var settlement = SettleInsuranceRecoveryAction(new RecoverInsuredProperty(hull.Id, claw));
                    if (settlement.Ok) order.InsuranceReconciled = true;
                }
            }
        }
        order.Status = HullRecoveryStatus.Completed;
        order.CompletedTick = State.Tick;
        hull.Status = "Recovered hull";
        hull.Voyage = Voyage.Idle;
        hull.Docked = false;
        hull.HitPoints = Math.Min(hull.MaximumHull, Math.Max(1f, hull.HitPoints));
        ReleaseRecoveryTowShip(order, "Tow returned");
        State.Progress.Repairs++;
        EmitFact(SettlementFactKind.RepairCompleted, $"hull-recovery:{order.Id}", $"hull-recovery:{order.Id}:complete:{State.Tick}",
            actor: Banner.Freehold.ToString(), receiver: order.Slipway.Value.ToString(), beneficiary: Banner.Freehold,
            quantity: 1, cost: order.Fee, ship: hull.Id,
            detail: $"hull={hull.Hull};value={order.RecoveryValue};insured={order.Insured};reconciled={order.InsuranceReconciled};title={hull.Banner}");
        Report($"{hull.Name} recovered at {Catalog.Sector(order.Slipway).Name}; recruit {hull.RequiredCrew} crew before service.", NoticeKind.Trade);
    }

    private void StepHullRecoveries()
    {
        if (State.HullRecoveryOrders is not { Count: > 0 } orders) return;
        foreach (var order in orders.ToList())
        {
            if (HullRecoveryTerminal(order.Status)) continue;
            if (Find(order.Hull) is not { } hull)
            {
                order.Status = HullRecoveryStatus.Lost;
                order.CompletedTick = State.Tick;
                ReleaseRecoveryTowShip(order, "Tow returned");
                continue;
            }
            if (order.Status == HullRecoveryStatus.Reserved && State.Tick >= order.DepartTick)
            {
                if (Find(order.TowShip) is not { Alive: true } tow)
                {
                    order.Status = HullRecoveryStatus.Lost;
                    order.CompletedTick = State.Tick;
                    continue;
                }
                tow.Fuel = Math.Max(0, tow.Fuel - 1);
                tow.Status = $"Towing {hull.Name}";
                tow.Voyage = Voyage.Waiting;
                order.Status = HullRecoveryStatus.TowEnRoute;
            }
            if (order.Status == HullRecoveryStatus.TowEnRoute && State.Tick >= order.ArriveTick)
            {
                hull.Sector = order.Slipway;
                hull.Next = order.Slipway;
                hull.Position = new System.Numerics.Vector2(120, 0);
                hull.Velocity = default;
                hull.Docked = false;
                hull.TransitSeconds = 0;
                if (Find(order.TowShip) is { } tow)
                {
                    tow.Sector = order.Slipway;
                    tow.Next = order.Slipway;
                    tow.Position = new System.Numerics.Vector2(120, 0);
                }
                order.Status = HullRecoveryStatus.Repairing;
                hull.Status = "Hull in slipway repair";
            }
            if (order.Status == HullRecoveryStatus.Repairing && State.Tick >= order.RepairReadyTick)
            {
                order.Status = HullRecoveryStatus.Repaired;
                hull.Crew = 0;
                var fraction = Math.Clamp(0.5f + 0.4f * order.RecoveryValue / Math.Max(1, order.BaseValue), 0.5f, 0.95f);
                hull.HitPoints = Math.Min(hull.MaximumHull, Math.Max(1f, hull.MaximumHull * fraction));
                hull.Status = "Recovered hull awaiting crew";
                EmitFact(SettlementFactKind.RepairCompleted, $"hull-recovery:{order.Id}", $"hull-recovery:{order.Id}:repaired:{State.Tick}",
                    actor: Banner.Freehold.ToString(), receiver: order.Slipway.Value.ToString(), beneficiary: Banner.Freehold,
                    quantity: 1, ship: hull.Id, detail: $"hull={hull.Hull};value={order.RecoveryValue};requiring_crew={hull.RequiredCrew}");
            }
            if (order.Status == HullRecoveryStatus.Repaired && hull.Alive && hull.Crew >= hull.RequiredCrew)
                CompleteHullRecovery(order, hull);
        }
    }

}


public sealed class SiteLabRecord
{
    public SectorId Sector { get; set; }
    public int SiteId { get; set; }
    public long EstablishedTick { get; set; }
    public bool Qualified { get; set; }
}

public sealed class BeaconShortcut
{
    public SectorId A { get; set; }
    public SectorId B { get; set; }
    public long SurveyedTick { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public Banner? Licensee { get; set; }
}

public sealed class VolatileSiteRecovery
{
    public int Id { get; set; }
    public int SiteId { get; set; }
    public SectorId Sector { get; set; }
    public long TriggeredTick { get; set; }
    public long ReadyTick { get; set; }
    public bool Resolved { get; set; }
    public int Damage { get; set; }
}

public enum DistressSurvivorStatus { Scouted, Recovered, Escorted, Evaded, Lost }

public sealed class DistressSurvivorRecord
{
    public int SiteId { get; set; }
    public SectorId Sector { get; set; }
    public DistressSurvivorStatus Status { get; set; }
    public int Survivors { get; set; }
    public int CargoExposed { get; set; }
    public int CargoRecovered { get; set; }
    public Banner Sponsor { get; set; }
    public bool PirateExposure { get; set; }
    public long UpdatedTick { get; set; }
    public long ResolvedTick { get; set; }
}

public sealed class IceOutpostDelivery
{
    public int SiteId { get; set; }
    public SectorId Refinery { get; set; }
    public int Units { get; set; }
    public long Tick { get; set; }
}

public sealed record RestoreStationSite(int SiteId) : Command;
public sealed record DismantleStationSite(int SiteId) : Command;
public sealed record RefitSiteLab(int SiteId) : Command;
public sealed record SurveyBeaconSite(int SiteId) : Command;
public sealed record LicenseBeaconSite(int SiteId, Banner Buyer) : Command;
public sealed record EstablishIceOutpost(int SiteId) : Command;
public sealed record DeliverIceOutpost(int SiteId, SectorId Refinery) : Command;
public sealed record TriggerVolatileSiteSurge(int SiteId) : Command;
public sealed record RecoverVolatileSite(int SiteId) : Command;
public sealed record ResolveDistressSite(int SiteId, SiteAction Action) : Command;

public sealed partial class Campaign
{
    public const int BeaconShortcutSeconds = 3;
    public const int BeaconShortcutFuel = 1;
    public const int VolatileRecoverySeconds = 20;
    public const int DistressExposedCargo = 3;

    public IReadOnlyList<BeaconShortcut> BeaconShortcuts => State.BeaconShortcuts ?? [];
    public IReadOnlyList<VolatileSiteRecovery> VolatileSiteRecoveries => State.VolatileSiteRecoveries ?? [];
    public IReadOnlyList<SiteLabRecord> SiteLabs => State.SiteLabs ?? [];

    private static string SurveyedLaneKey(SectorId a, SectorId b) =>
        $"{Math.Min(a.Value, b.Value)}:{Math.Max(a.Value, b.Value)}";

    public bool IsLaneSurveyed(SectorId a, SectorId b) =>
        Valid(a) && Valid(b) && a != b && State.SurveyedLanes?.Contains(SurveyedLaneKey(a, b)) == true;

    public bool HasBeaconShortcut(SectorId a, SectorId b)
    {
        if (!Valid(a) || !Valid(b) || a == b) return false;
        if (!IsLaneSurveyed(a, b)) return false;
        var low = Math.Min(a.Value, b.Value);
        var high = Math.Max(a.Value, b.Value);
        return State.BeaconShortcuts?.Any(shortcut => shortcut.A.Value == low && shortcut.B.Value == high) == true;
    }

    public bool TryGetBeaconShortcut(SectorId a, SectorId b, out int travelSeconds, out int fuel)
    {
        travelSeconds = 0;
        fuel = 0;
        if (!HasBeaconShortcut(a, b)) return false;
        travelSeconds = BeaconShortcutSeconds;
        fuel = BeaconShortcutFuel;
        return true;
    }

    // Beacon edges are transport-only: they never create a megastructure gate, territory or controller.
    public IEnumerable<TransportEdge> PhaseThreeTransportEdgesFrom(SectorId from, Banner banner)
    {
        foreach (var edge in TransportEdgesFrom(from, banner)) yield return edge;
        if (!Valid(from) || !Charted(from)) yield break;
        if (State.BeaconShortcuts is not { Count: > 0 } shortcuts) yield break;
        foreach (var shortcut in shortcuts)
        {
            var other = shortcut.A == from ? shortcut.B : shortcut.B == from ? shortcut.A : new SectorId(-1);
            if (other.Value < 0 || !Valid(other) || !Charted(other) || !HasBeaconShortcut(from, other)) continue;
            if (IsGateCrossing(from, other, banner)) continue;
            yield return new(from, other, TransportEdgeKind.Gate, BeaconShortcutSeconds, BeaconShortcutFuel);
        }
    }

    public bool SiteLabQualified(SectorId sector)
    {
        if (!Valid(sector)) return false;
        if (State.SiteLabs?.Any(lab => lab.Sector == sector && lab.Qualified) != true) return false;
        return At(sector).Port is { Owner: Banner.Freehold, Integrity: > 0 } port && Supplied(sector) && port.Has(Facility.Relay);
    }

    public ActionResult RestoreStationAtSite(int siteId)
    {
        if (FindSite(siteId) is not { } site) return ActionResult.Reject("Select a discovery site.");
        if (site.Kind != DiscoveryKind.AbandonedStation) return ActionResult.Reject("Only an abandoned station can be restored.");
        if (site.Status is DiscoveryStatus.Exhausted or DiscoveryStatus.Abandoned or DiscoveryStatus.Transferred)
            return ActionResult.Reject("The station structure was already consumed; it cannot be restored again.");
        if (At(site.Sector).Port is not null)
            return ActionResult.Reject("The anchor is already occupied; salvage or retrofit the existing port instead.");
        if (Flagship.Sector != site.Sector || Flagship.TransitSeconds > 0)
            return ActionResult.Reject("Visit the site to restore the station.");
        if (IsDeadspace(site.Sector)) return ActionResult.Reject("Deadspace drift cannot hold a station.");
        var port = new Port
        {
            Owner = Banner.Freehold, Facilities = Facilities.Relay | Facilities.Depot, Integrity = 140, Level = 1,
            SupplySeconds = 10, Stock = new(Alloy: 10, Cells: 10)
        };
        At(site.Sector).Port = port;
        At(site.Sector).Controller = null;
        At(site.Sector).ControlSeconds = 0;
        site.Status = DiscoveryStatus.Exhausted;
        site.Remaining = 0;
        site.Reserved = 0;
        site.ReservedAction = SiteAction.Restore;
        EmitFact(SettlementFactKind.DiscoveryVerified, $"site:{site.Id}", $"site:{site.Id}:restore:{State.Tick}",
            actor: Banner.Freehold.ToString(), receiver: site.Sector.Value.ToString(), beneficiary: Banner.Freehold,
            quantity: 1, detail: $"kind={site.Kind};qualification=relay_supply_pending");
        return ActionResult.Accept($"Restored station at {Catalog.Sector(site.Sector).Name}. Control still requires ordinary relay supply qualification; " +
            "the consumed structure cannot be restored again.");
    }

    public ActionResult DismantleStationAtSite(int siteId)
    {
        if (FindSite(siteId) is not { } site) return ActionResult.Reject("Select a discovery site.");
        if (site.Kind != DiscoveryKind.AbandonedStation) return ActionResult.Reject("Only an abandoned station can be dismantled.");
        if (site.Status is DiscoveryStatus.Exhausted or DiscoveryStatus.Abandoned or DiscoveryStatus.Transferred)
            return ActionResult.Reject("The station structure is already consumed or transferred.");
        if (At(site.Sector).Port is not null)
            return ActionResult.Reject("The anchor is occupied; retrofit the existing port instead of replacing it.");
        if (Flagship.Sector != site.Sector || Flagship.TransitSeconds > 0)
            return ActionResult.Reject("Visit the site to dismantle the station.");
        var recovered = new Load(Alloy: Math.Min(6, Math.Max(1, site.Remaining * 2)), Cells: Math.Min(4, Math.Max(1, site.Remaining)));
        if (recovered.Total > Flagship.Capacity - Flagship.Cargo.Total)
            return ActionResult.Reject("Hold is too full to dismantle the station stock.");
        Flagship.Cargo += recovered;
        foreach (var material in Catalog.Materials)
        {
            var units = recovered[material];
            if (units <= 0) continue;
            RecordEconomy(EconomyEntryKind.Salvage, site.Sector, Banner.Freehold, EconomyAccount.Natural,
                EconomyAccount.Vessel, material: material, units: units, ship: Flagship.Id);
        }
        site.Status = DiscoveryStatus.Exhausted;
        site.Remaining = 0;
        site.Reserved = 0;
        site.ReservedAction = SiteAction.Dismantle;
        EmitFact(SettlementFactKind.SalvageCompleted, $"site:{site.Id}", $"site:{site.Id}:dismantle:{State.Tick}",
            actor: Banner.Freehold.ToString(), receiver: site.Sector.Value.ToString(), beneficiary: Banner.Freehold,
            quantity: recovered.Total, detail: $"kind={site.Kind};structure=consumed");
        return ActionResult.Accept($"Dismantled the abandoned station for {recovered.Describe()}; the structure cannot be restored or dismantled again.");
    }

    public ActionResult RefitSiteAsLab(int siteId)
    {
        if (FindSite(siteId) is not { } site) return ActionResult.Reject("Select a discovery site.");
        if (site.Kind != DiscoveryKind.AbandonedStation) return ActionResult.Reject("Only an abandoned station can be refitted as a lab.");
        if (site.Status is DiscoveryStatus.Exhausted or DiscoveryStatus.Abandoned or DiscoveryStatus.Transferred)
            return ActionResult.Reject("The station site is already closed.");
        if (At(site.Sector).Port is not { Owner: Banner.Freehold, Integrity: > 0 } port || !Supplied(site.Sector))
            return ActionResult.Reject("A lab refit needs an owned, supplied Freehold station at the site.");
        if (!port.Has(Facility.Relay)) return ActionResult.Reject("A lab refit needs an ordinary relay qualification.");
        if (Flagship.Sector != site.Sector || Flagship.TransitSeconds > 0)
            return ActionResult.Reject("Visit the site to refit its laboratory.");
        port.Facilities |= Facilities.Depot;
        var labs = State.SiteLabs ??= [];
        var record = labs.Find(lab => lab.Sector == site.Sector);
        if (record is null)
        {
            record = new SiteLabRecord { Sector = site.Sector, SiteId = site.Id, EstablishedTick = State.Tick };
            labs.Add(record);
        }
        record.Qualified = true;
        record.EstablishedTick = State.Tick;
        site.Status = DiscoveryStatus.Exhausted;
        site.Remaining = 0;
        site.Reserved = 0;
        site.ReservedAction = SiteAction.RefitLab;
        EmitFact(SettlementFactKind.ProjectChanged, $"site:{site.Id}", $"site:{site.Id}:lab:{State.Tick}",
            actor: Banner.Freehold.ToString(), receiver: site.Sector.Value.ToString(), beneficiary: Banner.Freehold,
            quantity: 1, detail: $"kind={site.Kind};ownership=freehold_supplied_relay");
        return ActionResult.Accept($"Refitted the restored station at {Catalog.Sector(site.Sector).Name} as a qualified Freehold laboratory.");
    }

    public ActionResult SurveyBeaconSite(int siteId)
    {
        if (FindSite(siteId) is not { } site) return ActionResult.Reject("Select a discovery site.");
        if (site.Kind != DiscoveryKind.NavigationBeacon) return ActionResult.Reject("Only a navigation beacon can survey a shortcut.");
        if (site.Status is DiscoveryStatus.Exhausted or DiscoveryStatus.Abandoned or DiscoveryStatus.Transferred)
            return ActionResult.Reject("The beacon has already been surveyed, licensed or consumed.");
        if (Flagship.Sector != site.Sector || Flagship.TransitSeconds > 0)
            return ActionResult.Reject("Visit the beacon to survey its shortcut.");
        var home = Catalog.Home;
        if (site.Sector == home) return ActionResult.Reject("The home sector needs no beacon shortcut.");
        var low = Math.Min(home.Value, site.Sector.Value);
        var high = Math.Max(home.Value, site.Sector.Value);
        var lanes = State.SurveyedLanes ??= [];
        var key = $"{low}:{high}";
        if (!lanes.Contains(key)) lanes.Add(key);
        var shortcuts = State.BeaconShortcuts ??= [];
        if (!shortcuts.Any(shortcut => shortcut.A.Value == low && shortcut.B.Value == high))
            shortcuts.Add(new BeaconShortcut { A = new(low), B = new(high), SurveyedTick = State.Tick });
        site.Status = DiscoveryStatus.Exhausted;
        site.Reserved = 0;
        site.ReservedAction = SiteAction.Survey;
        EmitFact(SettlementFactKind.DiscoveryVerified, $"site:{site.Id}", $"site:{site.Id}:beacon:{State.Tick}",
            actor: Banner.Freehold.ToString(), receiver: site.Sector.Value.ToString(), beneficiary: Banner.Freehold,
            quantity: 1, detail: $"kind={site.Kind};edge=transport_only;lane={key};seconds={BeaconShortcutSeconds}");
        return ActionResult.Accept($"Surveyed a transport-only beacon shortcut between {Catalog.Sector(home).Name} and " +
            $"{Catalog.Sector(site.Sector).Name}: {BeaconShortcutSeconds}s / {BeaconShortcutFuel} fuel, no gate, territory or megastructure access.");
    }

    public ActionResult LicenseBeaconSite(int siteId, Banner buyer)
    {
        if (FindSite(siteId) is not { } site) return ActionResult.Reject("Select a discovery site.");
        if (site.Kind != DiscoveryKind.NavigationBeacon) return ActionResult.Reject("Only a navigation beacon chart can be licensed.");
        if (site.Status is DiscoveryStatus.Exhausted or DiscoveryStatus.Abandoned or DiscoveryStatus.Transferred)
            return ActionResult.Reject("The beacon chart is already closed or transferred.");
        if (buyer == Banner.Freehold || !DomainGuard.IsDefined(buyer))
            return ActionResult.Reject("Choose a foreign buyer for the chart license.");
        if ((int)buyer > (State.Config?.RivalCount ?? 3))
            return ActionResult.Reject("That house is not active on this chart.");
        var price = 45 + site.Remaining * 12;
        if (State.Factions.FirstOrDefault(faction => faction.Banner == buyer) is not { } faction || faction.Credits < price)
            return ActionResult.Reject("Buyer cannot fund this chart license.");
        faction.Credits -= price;
        Of(Banner.Freehold).Credits = (int)Math.Min(int.MaxValue, (long)Of(Banner.Freehold).Credits + price);
        RecordEconomy(EconomyEntryKind.FactionActivity, site.Sector, Banner.Freehold,
            EconomyAccount.Faction, EconomyAccount.Faction, price);
        site.RightsOwner = buyer;
        site.Status = DiscoveryStatus.Transferred;
        site.Reserved = 0;
        site.ReservedAction = SiteAction.License;
        if (State.BeaconShortcuts is { } shortcuts)
            foreach (var shortcut in shortcuts)
                if (shortcut.A == Catalog.Home && shortcut.B == site.Sector || shortcut.A == site.Sector && shortcut.B == Catalog.Home)
                    shortcut.Licensee = buyer;
        EmitFact(SettlementFactKind.OwnershipChanged, $"site:{site.Id}", $"site:{site.Id}:license:{buyer}:{State.Tick}",
            actor: Banner.Freehold.ToString(), receiver: site.Sector.Value.ToString(), beneficiary: buyer,
            quantity: 1, cost: price, detail: $"kind={site.Kind};chart_licensee={buyer}");
        return ActionResult.Accept($"Licensed the beacon chart at {Catalog.Sector(site.Sector).Name} to {Catalog.Faction(buyer).Name} " +
            $"for {price} cr; a transport-only shortcut still requires surveyed access.");
    }

    public ActionResult EstablishIceOutpost(int siteId)
    {
        if (FindSite(siteId) is not { } site) return ActionResult.Reject("Select a discovery site.");
        if (site.Kind != DiscoveryKind.IceField) return ActionResult.Reject("Only an ice field can host a supply outpost.");
        if (site.Status is DiscoveryStatus.Exhausted or DiscoveryStatus.Abandoned or DiscoveryStatus.Transferred)
            return ActionResult.Reject("The ice field is already closed or sold.");
        if (Flagship.Sector != site.Sector || Flagship.TransitSeconds > 0)
            return ActionResult.Reject("Visit the ice field to establish the outpost.");
        if (At(site.Sector).Port is { Owner: not Banner.Freehold })
            return ActionResult.Reject("A foreign station already holds this anchor.");
        if (At(site.Sector).Port is not { } port)
        {
            port = new Port
            {
                Owner = Banner.Freehold, Facilities = Facilities.Depot | Facilities.Relay, Integrity = 130,
                Level = 1, SupplySeconds = 8, Stock = new(Cells: 8)
            };
            At(site.Sector).Port = port;
        }
        port.Facilities |= Facilities.Depot | Facilities.Relay;
        site.Status = DiscoveryStatus.Reserved;
        site.ReservedAction = SiteAction.Outpost;
        site.Reserved = Math.Max(1, Math.Min(site.Remaining, site.SeedUnits));
        EmitFact(SettlementFactKind.ProjectChanged, $"site:{site.Id}", $"site:{site.Id}:outpost:{State.Tick}",
            actor: Banner.Freehold.ToString(), receiver: site.Sector.Value.ToString(), beneficiary: Banner.Freehold,
            quantity: site.Remaining, detail: $"kind={site.Kind};outpost=supplied_depot");
        return ActionResult.Accept($"Established a supply outpost at {Catalog.Sector(site.Sector).Name}; {site.Remaining} t of ice remain for a named refinery delivery.");
    }

    public ActionResult DeliverIceToOutpost(int siteId, SectorId refinery)
    {
        if (FindSite(siteId) is not { } site) return ActionResult.Reject("Select a discovery site.");
        if (site.Kind != DiscoveryKind.IceField) return ActionResult.Reject("Only an ice field outpost delivers ice.");
        if (State.IceOutpostDeliveries?.Any(delivery => delivery.SiteId == site.Id) == true)
            return ActionResult.Reject("That ice field has already been delivered once.");
        if (site.Status is DiscoveryStatus.Exhausted or DiscoveryStatus.Abandoned or DiscoveryStatus.Transferred)
            return ActionResult.Reject("The ice field is already closed or transferred.");
        if (At(site.Sector).Port is not { Owner: Banner.Freehold } outpost || !outpost.Has(Facility.Depot))
            return ActionResult.Reject("Establish a Freehold supply outpost at the ice field first.");
        if (!Valid(refinery) || At(refinery).Port is not { Owner: Banner.Freehold, Integrity: > 0 } target || !target.Has(Facility.Refinery))
            return ActionResult.Reject("Name a supplied owned refinery port to receive the ice.");
        var units = site.Remaining;
        if (units <= 0) return ActionResult.Reject("No ice remains at this field.");
        if (AvailableCapacity(refinery, false) < units)
            return ActionResult.Reject("The named refinery warehouse lacks room for the ice delivery.");
        target.Stock = target.Stock.Add(Material.Ice, units);
        RecordStockFlow(target, Material.Ice, StockPool.Depot, units);
        RecordEconomy(EconomyEntryKind.DepotTransfer, site.Sector, Banner.Freehold, EconomyAccount.Depot,
            EconomyAccount.Depot, material: Material.Ice, units: units);
        var deliveries = State.IceOutpostDeliveries ??= [];
        deliveries.Add(new IceOutpostDelivery { SiteId = site.Id, Refinery = refinery, Units = units, Tick = State.Tick });
        site.Remaining = 0;
        site.Reserved = 0;
        site.Status = DiscoveryStatus.Exhausted;
        site.ReservedAction = SiteAction.Outpost;
        EmitFact(SettlementFactKind.FreightDelivered, $"ice-outpost:{site.Id}", $"ice-outpost:{site.Id}:{refinery.Value}:{State.Tick}",
            actor: Banner.Freehold.ToString(), receiver: refinery.Value.ToString(), beneficiary: Banner.Freehold,
            quantity: units, origin: site.Sector, destination: refinery, material: Material.Ice,
            detail: $"kind={site.Kind};outpost={site.Sector.Value};refinery={refinery.Value}");
        return ActionResult.Accept($"Delivered {units} t of ice from the outpost into {Catalog.Sector(refinery).Name}'s refinery stock and forecast; the field is exhausted.");
    }

    public bool VolatileRecoveryPending(int siteId) =>
        State.VolatileSiteRecoveries?.Any(record => record.SiteId == siteId && !record.Resolved) == true;

    public VolatileSiteRecovery? VolatileRecoveryAt(int siteId) =>
        State.VolatileSiteRecoveries?.Find(record => record.SiteId == siteId && !record.Resolved);

    public ActionResult TriggerVolatileSurge(int siteId)
    {
        if (FindSite(siteId) is not { } site) return ActionResult.Reject("Select a discovery site.");
        if (site.Kind != DiscoveryKind.VolatileVein) return ActionResult.Reject("Only a volatile vein can surge.");
        if (site.Status != DiscoveryStatus.Reserved || site.ReservedAction is not (SiteAction.Rush or SiteAction.Careful))
            return ActionResult.Reject("Reserve Careful or Rush work at the volatile vein before triggering a surge.");
        if (Flagship.Sector != site.Sector || Flagship.TransitSeconds > 0)
            return ActionResult.Reject("Visit the volatile vein to work it.");
        if (VolatileRecoveryPending(site.Id)) return ActionResult.Reject("Recovery work is already pending at this vein.");
        var record = new VolatileSiteRecovery
        {
            Id = ++State.NextVolatileRecoveryId, SiteId = site.Id, Sector = site.Sector,
            TriggeredTick = State.Tick, ReadyTick = State.Tick + VolatileRecoverySeconds * (long)TicksPerSecond
        };
        var hurt = 0;
        foreach (var ship in State.Ships)
        {
            if (!ship.Alive || ship.Banner != Banner.Freehold || ship.Sector != site.Sector) continue;
            var fraction = site.ReservedAction == SiteAction.Rush ? 0.1f : 0.05f;
            ship.HitPoints = Math.Max(1f, ship.HitPoints - ship.MaximumHull * fraction);
            hurt++;
        }
        record.Damage = hurt;
        (State.VolatileSiteRecoveries ??= []).Add(record);
        site.ActiveProject = record.Id;
        site.Reserved = Math.Max(1, Math.Min(site.Reserved, site.Remaining));
        if (site.Remaining == 0)
        {
            site.Status = DiscoveryStatus.Exhausted;
            site.Reserved = 0;
        }
        EmitFact(SettlementFactKind.ProjectChanged, $"volatile:{site.Id}", $"volatile:{site.Id}:surge:{record.Id}:{State.Tick}",
            actor: Banner.Freehold.ToString(), receiver: site.Sector.Value.ToString(), beneficiary: Banner.Freehold,
            quantity: hurt, detail: $"action={site.ReservedAction};recovery_ready={record.ReadyTick}");
        return ActionResult.Accept($"Volatile surge damaged {hurt} nearby Freehold ship(s); recover the vein in {VolatileRecoverySeconds}s before working it again.");
    }

    public ActionResult RecoverVolatileSite(int siteId)
    {
        if (FindSite(siteId) is not { } site) return ActionResult.Reject("Select a discovery site.");
        if (VolatileRecoveryAt(site.Id) is not { } record) return ActionResult.Reject("No volatile recovery work is pending at that site.");
        if (State.Tick < record.ReadyTick)
        {
            var seconds = (int)Math.Ceiling((record.ReadyTick - State.Tick) / (double)TicksPerSecond);
            return ActionResult.Reject($"Recovery work needs {seconds}s more before the volatile vein is safe.");
        }
        record.Resolved = true;
        site.ActiveProject = 0;
        EmitFact(SettlementFactKind.RepairCompleted, $"volatile:{site.Id}", $"volatile:{site.Id}:recovered:{record.Id}:{State.Tick}",
            actor: Banner.Freehold.ToString(), receiver: site.Sector.Value.ToString(), beneficiary: Banner.Freehold,
            quantity: 1, detail: $"recovery={record.Id};damage={record.Damage}");
        return ActionResult.Accept($"Recovered the volatile vein at site {site.Id}; the site can be worked again.");
    }

    public DistressSurvivorRecord? DistressSurvivorsAt(int siteId) =>
        State.DistressSurvivors?.Find(record => record.SiteId == siteId);

    public ActionResult ResolveDistressSite(int siteId, SiteAction action)
    {
        if (FindSite(siteId) is not { } site) return ActionResult.Reject("Select a discovery site.");
        if (site.Kind != DiscoveryKind.DistressSignal) return ActionResult.Reject("Only a distress signal has survivors.");
        if (action is not (SiteAction.Scout or SiteAction.Recover or SiteAction.Escort or SiteAction.Evade))
            return ActionResult.Reject("Choose scout, recover, escort or evade for a distress signal.");
        if (site.Status is DiscoveryStatus.Exhausted or DiscoveryStatus.Abandoned or DiscoveryStatus.Transferred)
            return ActionResult.Reject("The distress signal is already resolved.");
        if (Flagship.Sector != site.Sector || Flagship.TransitSeconds > 0)
            return ActionResult.Reject("Visit the distress signal to investigate.");
        var records = State.DistressSurvivors ??= [];
        var record = records.Find(item => item.SiteId == site.Id);
        if (record?.ResolvedTick > 0) return ActionResult.Reject("That distress call was already resolved once.");
        if (record is null)
        {
            record = new DistressSurvivorRecord
            {
                SiteId = site.Id, Sector = site.Sector, Status = DistressSurvivorStatus.Lost,
                Survivors = Math.Max(1, site.Remaining), CargoExposed = Math.Min(DistressExposedCargo, Math.Max(1, site.SeedUnits)),
                Sponsor = Banner.Meridian, PirateExposure = true
            };
            records.Add(record);
        }
        if (action is SiteAction.Recover or SiteAction.Escort && record.Status != DistressSurvivorStatus.Scouted)
            return ActionResult.Reject("Scout the distress signal before committing a rescue or escort.");
        record.UpdatedTick = State.Tick;
        if (action == SiteAction.Scout)
        {
            record.Status = DistressSurvivorStatus.Scouted;
            site.Status = DiscoveryStatus.Reserved;
            site.ReservedAction = SiteAction.Scout;
            site.Reserved = Math.Max(1, Math.Min(site.Remaining, site.SeedUnits));
            EmitFact(SettlementFactKind.SurveyObserved, $"distress:{site.Id}", $"distress:{site.Id}:scout:{State.Tick}",
                actor: Banner.Freehold.ToString(), receiver: site.Sector.Value.ToString(), beneficiary: Banner.Freehold,
                quantity: record.Survivors, material: Material.Cells,
                detail: $"survivors={record.Survivors};cargo_exposed={record.CargoExposed};pirate_exposure={record.PirateExposure}");
            return ActionResult.Accept($"Scouted {record.Survivors} survivors and {record.CargoExposed} t of exposed cargo at site {site.Id}; " +
                "pirate exposure remains active until rescue or evasion.");
        }
        if (action == SiteAction.Recover)
        {
            var room = Math.Max(0, Flagship.Capacity - Flagship.Cargo.Total);
            var cargo = Math.Min(record.CargoExposed, room);
            if (cargo > 0)
            {
                Flagship.Cargo = Flagship.Cargo.Add(Material.Cells, cargo);
                RecordEconomy(EconomyEntryKind.Salvage, site.Sector, Banner.Freehold, EconomyAccount.Natural,
                    EconomyAccount.Vessel, material: Material.Cells, units: cargo, ship: Flagship.Id);
            }
            record.CargoRecovered = cargo;
            record.Status = DistressSurvivorStatus.Recovered;
            record.PirateExposure = false;
            record.ResolvedTick = State.Tick;
            site.Status = DiscoveryStatus.Exhausted;
            site.Remaining = 0;
            site.Reserved = 0;
            site.ReservedAction = SiteAction.Recover;
            AdjustStanding(Banner.Meridian, 2, "Recovered distress survivors");
            EmitFact(SettlementFactKind.RescueCompleted, $"distress:{site.Id}", $"distress:{site.Id}:recover:{State.Tick}",
                actor: Banner.Freehold.ToString(), receiver: site.Sector.Value.ToString(), beneficiary: Banner.Freehold,
                quantity: record.Survivors, material: Material.Cells,
                detail: $"survivors={record.Survivors};cargo_exposed={record.CargoExposed};cargo_recovered={cargo};returned={cargo}");
            return ActionResult.Accept($"Recovered {record.Survivors} survivors at site {site.Id}; {cargo} of {record.CargoExposed} exposed cargo returned in the hold and " +
                "Meridian trust rose.");
        }
        if (action == SiteAction.Escort)
        {
            record.Status = DistressSurvivorStatus.Escorted;
            record.PirateExposure = false;
            record.ResolvedTick = State.Tick;
            site.Status = DiscoveryStatus.Exhausted;
            site.Remaining = 0;
            site.Reserved = 0;
            site.ReservedAction = SiteAction.Escort;
            AdjustStanding(Banner.Meridian, 3, "Escorted distress survivors");
            EmitFact(SettlementFactKind.EscortCompleted, $"distress:{site.Id}", $"distress:{site.Id}:escort:{State.Tick}",
                actor: Banner.Freehold.ToString(), receiver: site.Sector.Value.ToString(), beneficiary: Banner.Freehold,
                quantity: record.Survivors,
                detail: $"survivors={record.Survivors};cargo_exposed={record.CargoExposed};cargo_recovered=0;escorted=true");
            return ActionResult.Accept($"Escorted {record.Survivors} survivors from site {site.Id}; no cargo returned with the escort and " +
                "Meridian trust rose.");
        }
        record.Status = DistressSurvivorStatus.Evaded;
        record.PirateExposure = false;
        record.ResolvedTick = State.Tick;
        site.Status = DiscoveryStatus.Abandoned;
        site.Remaining = 0;
        site.Reserved = 0;
        site.ReservedAction = SiteAction.Evade;
        AdjustStanding(Banner.Cinder, 1, "Evaded distress ambush");
        EmitFact(SettlementFactKind.PersonnelChanged, $"distress:{site.Id}", $"distress:{site.Id}:evade:{State.Tick}",
            actor: Banner.Freehold.ToString(), receiver: site.Sector.Value.ToString(), beneficiary: Banner.Freehold,
            quantity: 0, detail: $"survivors_returned=0;cargo_recovered=0;exposed={record.CargoExposed};pirate_exposure=false");
        return ActionResult.Accept($"Evaded the distress ambush at site {site.Id}; no survivors or cargo returned, pirate exposure cleared and " +
            "Cinder noted the evasion.");
    }

}


public enum ArtifactRecoveryStatus { Open, Recovered, Lost }

public sealed class ArtifactRecoveryClaim
{
    public int Id { get; set; }
    public RelicKind Relic { get; set; }
    public ArtifactHostKind Host { get; set; }
    public SectorId Sector { get; set; }
    public Banner Claimant { get; set; }
    public ArtifactRecoveryStatus Status { get; set; }
    public long ClaimedTick { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public SectorId? RecoveredSector { get; set; }
    public long RecoveredTick { get; set; }
}

public sealed record ArtifactHostEffect(RelicKind Relic, ArtifactHostKind? Host, SectorId? Sector, bool Active,
    bool Carried, string Passive, string Activated, string TradeOff, int SupplyBonus, bool LabResearchUnlocked);

public sealed partial class Campaign
{
    public IReadOnlyList<ArtifactRecoveryClaim> ArtifactRecoveryClaims => State.ArtifactRecoveryClaims ?? [];
    public ArtifactRecoveryClaim? FindArtifactRecoveryClaim(int id) =>
        State.ArtifactRecoveryClaims?.Find(claim => claim.Id == id);

    private bool ArtifactHostValid(ArtifactPlacement placement)
    {
        if (!Valid(placement.Sector)) return false;
        var sector = At(placement.Sector);
        return placement.Host switch
        {
            ArtifactHostKind.Port => sector.Port is { Owner: Banner.Freehold, Integrity: > 0 },
            ArtifactHostKind.Relay => sector.Port is { Owner: Banner.Freehold, Integrity: > 0 } relay && relay.Has(Facility.Relay),
            ArtifactHostKind.Lab => IsLabOperational(placement.Sector) && sector.Port is { } lab && lab.Has(Facility.Relay),
            _ => false
        };
    }

    public ArtifactHostEffect ArtifactHostEffectFor(RelicKind relic)
    {
        var placement = ArtifactHost(relic);
        var carried = Exploration.Relics.Contains(relic);
        var host = placement?.Host ?? (carried ? ArtifactHostKind.Ship : (ArtifactHostKind?)null);
        var sector = placement?.Sector;
        var active = placement is null ? carried : ArtifactHostValid(placement);
        var passive = relic switch
        {
            RelicKind.FluxCondenser => host == ArtifactHostKind.Lab ? "Reactor and fuel-processing research path" :
                host is ArtifactHostKind.Port or ArtifactHostKind.Relay ? "Relay capacitor endurance" : "Flagship heat control",
            RelicKind.PreCollapseBeacon => host == ArtifactHostKind.Lab ? "Gate and navigation research path" :
                host is ArtifactHostKind.Port or ArtifactHostKind.Relay ? "Long-range communications and sensor relay" : "Long-range probe reach",
            RelicKind.AegisMatrix => host == ArtifactHostKind.Lab ? "Emergency protection research path" :
                host is ArtifactHostKind.Port or ArtifactHostKind.Relay ? "Station defense and emergency shield" : "Flagship shield regeneration",
            RelicKind.DeepCoreLens => host == ArtifactHostKind.Lab ? "Deep extraction research path" :
                host is ArtifactHostKind.Port or ArtifactHostKind.Relay ? "Geological mapping and deep extraction" : "Precision scanning and survey",
            _ => "Unknown artifact"
        };
        var activated = relic switch
        {
            RelicKind.FluxCondenser => "Relic Triumph: charges up to 15s supply across Freehold relays",
            RelicKind.PreCollapseBeacon => "Relic Triumph: +25 Charter Authority and +100 Operational Data",
            RelicKind.AegisMatrix => "Relic Triumph: restores all Freehold shields",
            RelicKind.DeepCoreLens => "Relic Triumph: surveys all sector belts",
            _ => ""
        };
        var tradeOff = host == ArtifactHostKind.Lab ? "Lab research unlocks only while the operational carried and station effect is off." :
            host == ArtifactHostKind.Ship ? "Carried effect replaces any installed station or lab host effect." :
            "Installed host effect replaces the equivalent carried effect; moving never refreshes the shared cooldown.";
        var supplyBonus = relic == RelicKind.FluxCondenser
            ? host == ArtifactHostKind.Relay ? 6 : host == ArtifactHostKind.Port ? 3 : 0
            : 0;
        return new(relic, host, sector, active, carried && host == ArtifactHostKind.Ship, passive, activated, tradeOff,
            supplyBonus, host == ArtifactHostKind.Lab);
    }

    public int ArtifactRelaySupplyBonus(SectorId sector)
    {
        if (ArtifactHost(RelicKind.FluxCondenser) is not { } placement || !ArtifactHostValid(placement) ||
            placement.Sector != sector) return 0;
        return placement.Host == ArtifactHostKind.Relay ? 6 : placement.Host == ArtifactHostKind.Port ? 3 : 0;
    }

    public bool ArtifactLabResearchUnlocked(RelicKind relic) =>
        ArtifactHost(relic) is { Host: ArtifactHostKind.Lab } placement && ArtifactHostValid(placement);

    // Returns the number of newly opened claims. Lost hosts move the artifact into one claim,
    // never duplicating it in carried relics or leaving a stale placement behind.
    public int RefreshArtifactHostClaims()
    {
        if (State.ArtifactPlacements is not { Count: > 0 } placements) return 0;
        var opened = 0;
        foreach (var placement in placements.ToList())
        {
            if (ArtifactHostValid(placement)) continue;
            placements.Remove(placement);
            if (State.ArtifactRecoveryClaims?.Any(claim => claim.Relic == placement.Relic && claim.Status == ArtifactRecoveryStatus.Open) == true)
                continue;
            var claim = new ArtifactRecoveryClaim
            {
                Id = ++State.NextArtifactClaimId, Relic = placement.Relic, Host = placement.Host,
                Sector = placement.Sector, Claimant = Banner.Freehold, Status = ArtifactRecoveryStatus.Open,
                ClaimedTick = State.Tick
            };
            (State.ArtifactRecoveryClaims ??= []).Add(claim);
            opened++;
            EmitFact(SettlementFactKind.ClaimChanged, $"artifact:{placement.Relic}", $"artifact:{placement.Relic}:claim:{claim.Id}",
                actor: Banner.Freehold.ToString(), receiver: placement.Sector.Value.ToString(), beneficiary: Banner.Freehold,
                quantity: 1, detail: $"host={placement.Host};sector={placement.Sector.Value};claim={claim.Id}");
        }
        return opened;
    }

    public ActionResult RecoverArtifactClaim(int claimId)
    {
        if (FindArtifactRecoveryClaim(claimId) is not { } claim) return ActionResult.Reject("Select an artifact recovery claim.");
        if (claim.Status != ArtifactRecoveryStatus.Open) return ActionResult.Reject("The artifact claim is already closed.");
        if (!Valid(claim.Sector)) return ActionResult.Reject("The claim sector is invalid.");
        if (Flagship.Sector != claim.Sector || Flagship.TransitSeconds > 0)
            return ActionResult.Reject("Fly the flagship to the claim location to recover the artifact.");
        var sector = At(claim.Sector);
        if (sector.Controller != Banner.Freehold && sector.Port is not { Owner: Banner.Freehold, Integrity: > 0 })
            return ActionResult.Reject("Recover the artifact only in a Freehold-controlled sector or port.");
        State.ArtifactPlacements?.RemoveAll(placement => placement.Relic == claim.Relic);
        if (!Exploration.Relics.Contains(claim.Relic)) Exploration.Relics.Add(claim.Relic);
        claim.Status = ArtifactRecoveryStatus.Recovered;
        claim.RecoveredSector = claim.Sector;
        claim.RecoveredTick = State.Tick;
        EmitFact(SettlementFactKind.OwnershipChanged, $"artifact:{claim.Relic}", $"artifact:{claim.Relic}:recovered:{claim.Id}:{State.Tick}",
            actor: Banner.Freehold.ToString(), receiver: claim.Sector.Value.ToString(), beneficiary: Banner.Freehold,
            quantity: 1, detail: $"claim={claim.Id};host={claim.Host};one_custody=true");
        return ActionResult.Accept($"{claim.Relic} recovered from claim {claim.Id} into flagship custody; exactly one host or carrier holds it.");
    }

    private void ApplyArtifactHostEffects()
    {
        if (State.ArtifactPlacements is not { Count: > 0 } placements) return;
        foreach (var placement in placements)
        {
            if (!ArtifactHostValid(placement)) continue;
            if (At(placement.Sector).Port is not { } port) continue;
            if (placement.Relic == RelicKind.FluxCondenser && placement.Host is ArtifactHostKind.Relay or ArtifactHostKind.Port)
                port.SupplySeconds = Math.Min(20, port.SupplySeconds + 1);
            else if (placement.Relic == RelicKind.AegisMatrix && placement.Host is ArtifactHostKind.Relay or ArtifactHostKind.Port)
                port.Integrity = Math.Min(port.MaximumIntegrity, port.Integrity + 1);
        }
    }

    private void StepArtifactHosts()
    {
        RefreshArtifactHostClaims();
        ApplyArtifactHostEffects();
    }

}


public sealed partial class Campaign
{
    internal void StepPhaseThreeSystems()
    {
        StepRivalSiteClaims();
        StepHullRecoveries();
        StepArtifactHosts();
    }

    public ActionResult ExecutePhaseThree(Command command)
    {
        if (command.ValidateShape() is { Ok: false } shape) return shape;
        return command switch
        {
            DeployRivalExpedition deploy => DeployRivalExpedition(deploy),
            RespondRivalSiteClaim respond => RespondRivalSiteClaim(respond),
            WithdrawRivalSiteClaim withdraw => WithdrawRivalSiteClaim(withdraw),
            PurchaseTechnologyLicense purchase => PurchaseTechnologyLicense(purchase),
            RevokeTechnologyLicense revoke => RevokeTechnologyLicense(revoke),
            OrderLicensedProduction production => OrderLicensedProduction(production),
            ReserveHullRecovery reserve => ReserveHullRecovery(reserve),
            CancelHullRecovery cancel => CancelHullRecovery(cancel),
            RegisterRecoveredSample register => RegisterRecoveredSample(register),
            ReverseEngineerSample reverse => ReverseEngineerSample(reverse),
            SellRecoveredSample sell => SellRecoveredSample(sell),
            InstallRecoveredSample install => InstallRecoveredSample(install),
            RecordTechnologyEvidence record => RecordTechnologyEvidence(record),
            StartTechnologyWithEvidence start => StartTechnologyWithEvidence(start),
            RelocateLabWork relocate => RelocateLabWork(relocate),
            RestoreStationSite restore => RestoreStationAtSite(restore.SiteId),
            DismantleStationSite dismantle => DismantleStationAtSite(dismantle.SiteId),
            RefitSiteLab refit => RefitSiteAsLab(refit.SiteId),
            SurveyBeaconSite survey => SurveyBeaconSite(survey.SiteId),
            LicenseBeaconSite license => LicenseBeaconSite(license.SiteId, license.Buyer),
            EstablishIceOutpost establish => EstablishIceOutpost(establish.SiteId),
            DeliverIceOutpost deliver => DeliverIceToOutpost(deliver.SiteId, deliver.Refinery),
            TriggerVolatileSiteSurge surge => TriggerVolatileSurge(surge.SiteId),
            RecoverVolatileSite recoverVolatile => RecoverVolatileSite(recoverVolatile.SiteId),
            ResolveDistressSite distress => ResolveDistressSite(distress.SiteId, distress.Action),
            _ => ActionResult.Reject("Unknown phase-three instruction.")
        };
    }

    internal static bool ValidPhaseThreeSystems(CampaignState state)
    {
        if (state is null) return false;
        if (state.NextRivalSiteClaimId < 0 || state.NextTechnologyLicenseId < 0 ||
            state.NextLicensedProductionOrderId < 0 || state.NextRecoveredSampleId < 0 ||
            state.NextEvidenceId < 0 || state.NextHullRecoveryId < 0 || state.NextVolatileRecoveryId < 0 ||
            state.NextArtifactClaimId < 0) return false;

        if (state.RivalSiteClaims is { } claims)
        {
            if (claims.Count > 64) return false;
            var ids = new HashSet<int>();
            foreach (var claim in claims)
                if (claim is null || claim.Id <= 0 || claim.Id > state.NextRivalSiteClaimId || !ids.Add(claim.Id) ||
                    claim.SiteId <= 0 || !DomainGuard.IsDefined(claim.Banner) || claim.Banner == Banner.Freehold ||
                    !Enum.IsDefined(claim.Action) || !Enum.IsDefined(claim.Terms) || !Enum.IsDefined(claim.Status) ||
                    claim.Ship.Value <= 0 || claim.Ship.Value >= state.NextShip || !Valid(claim.Home) ||
                    claim.HeldCredits < 0 || claim.Price < 0 || claim.CommittedUnits < 0 || claim.Hops < 0 ||
                    claim.ReservedAt < 0 || claim.ReservedAt > state.Tick || claim.TravelStartTick < claim.ReservedAt ||
                    claim.ArriveTick < claim.TravelStartTick || claim.WorkDoneTick < claim.ArriveTick ||
                    claim.ReturnDoneTick < claim.WorkDoneTick || claim.ConcessionEndTick < 0 ||
                    claim.CompletedTick < 0 || claim.CompletedTick > state.Tick ||
                    claim.Note is { Length: > 160 }) return false;
        }

        if (state.TechnologyLicenses is { } licenses)
        {
            if (licenses.Count > 128) return false;
            var ids = new HashSet<int>();
            foreach (var license in licenses)
                if (license is null || license.Id <= 0 || license.Id > state.NextTechnologyLicenseId || !ids.Add(license.Id) ||
                    license.Licensor == Banner.Freehold || !DomainGuard.IsDefined(license.Licensor) ||
                    !Enum.IsDefined(license.Asset) || !Enum.IsDefined(license.Origin) ||
                    (license.Asset == LicenseAsset.Hull ? !Enum.IsDefined(license.Hull) : !DomainGuard.IsDefined(license.Module)) ||
                    license.InitialRuns is < 1 or > 20 || license.RunsRemaining < 0 || license.RunsRemaining > license.InitialRuns ||
                    license.StartTick < 0 || license.StartTick > state.Tick || license.EndTick < license.StartTick || license.Fee < 0 ||
                    license.RevokedTick < 0 || license.RevokedTick > state.Tick ||
                    license.Revoked && license.RevokedTick < license.StartTick ||
                    license.Note is { Length: > 160 }) return false;
        }

        if (state.LicensedProductionOrders is { } productionOrders)
        {
            if (productionOrders.Count > 128) return false;
            var ids = new HashSet<int>();
            foreach (var order in productionOrders)
                if (order is null || order.Id <= 0 || order.Id > state.NextLicensedProductionOrderId || !ids.Add(order.Id) ||
                    order.LicenseId <= 0 || order.LicenseId > state.NextTechnologyLicenseId ||
                    !Enum.IsDefined(order.Asset) || order.Yard.Value < 0 || order.Yard.Value >= Catalog.SectorCount ||
                    order.Copies is < 1 or > 10 || order.Fee < 0 || order.OrderedTick < 0 || order.OrderedTick > state.Tick ||
                    (order.Asset == LicenseAsset.Hull ? !Enum.IsDefined(order.Hull) : !DomainGuard.IsDefined(order.Module)) ||
                    order.Asset == LicenseAsset.Module && !order.Delivered) return false;
        }

        if (state.RecoveredSamples is { } samples)
        {
            if (samples.Count > 128) return false;
            var ids = new HashSet<int>();
            foreach (var sample in samples)
                if (sample is null || sample.Id <= 0 || sample.Id > state.NextRecoveredSampleId || !ids.Add(sample.Id) ||
                    !Enum.IsDefined(sample.Asset) || sample.Origin == Banner.Freehold || !DomainGuard.IsDefined(sample.Origin) ||
                    string.IsNullOrWhiteSpace(sample.Provenance) || sample.Provenance.Length > 96 ||
                    sample.SourceSiteId < 0 || sample.Generation < 0 || sample.Value <= 0 ||
                    sample.RecoveredTick < 0 || sample.RecoveredTick > state.Tick ||
                    (sample.Asset == LicenseAsset.Hull ? !Enum.IsDefined(sample.Hull) : !DomainGuard.IsDefined(sample.Module)) ||
                    sample.Consumed && (string.IsNullOrWhiteSpace(sample.ConsumedBy) || sample.ConsumedBy.Length > 96 ||
                        sample.ConsumedTick < sample.RecoveredTick || sample.ConsumedTick > state.Tick) ||
                    !sample.Consumed && (sample.ConsumedBy is not null || sample.ConsumedTick != 0)) return false;
        }

        if (state.TechnologyEvidence is { } evidence)
        {
            if (evidence.Count > 128) return false;
            var ids = new HashSet<int>();
            foreach (var item in evidence)
                if (item is null || item.Id <= 0 || item.Id > state.NextEvidenceId || !ids.Add(item.Id) ||
                    !Enum.IsDefined(item.Field) || string.IsNullOrWhiteSpace(item.Provenance) || item.Provenance.Length > 96 ||
                    !Valid(item.Sector) || item.SourceSiteId < 0 || item.SourceGeneration < 0 || item.Units is < 1 or > 10 ||
                    item.Tick < 0 || item.Tick > state.Tick ||
                    item.Consumed && (string.IsNullOrWhiteSpace(item.ConsumedBy) || item.ConsumedBy.Length > 96 ||
                        item.ConsumedTick < item.Tick || item.ConsumedTick > state.Tick) ||
                    !item.Consumed && (item.ConsumedBy is not null || item.ConsumedTick != 0)) return false;
        }

        if (state.TechnologyEvidenceUses is { } uses)
        {
            if (uses.Count > 128) return false;
            foreach (var use in uses)
                if (use is null || use.ProjectId <= 0 || use.EvidenceId <= 0 ||
                    use.EvidenceId > state.NextEvidenceId || use.Tick < 0 || use.Tick > state.Tick) return false;
        }

        if (state.HullRecoveryOrders is { } hullOrders)
        {
            if (hullOrders.Count > 64) return false;
            var ids = new HashSet<int>();
            foreach (var order in hullOrders)
            {
                if (order is null || order.Id <= 0 || order.Id > state.NextHullRecoveryId || !ids.Add(order.Id) ||
                    order.Hull.Value <= 0 || order.Hull.Value >= state.NextShip ||
                    order.TowShip.Value <= 0 || order.TowShip.Value >= state.NextShip ||
                    order.TowShip == order.Hull || !Valid(order.WreckSector) || !Valid(order.Slipway) ||
                    !NonNegativeLoad(order.Parts) || order.CrewReserved is < 0 or > 10 ||
                    order.Fee < 0 || order.BaseValue <= 0 || order.RecoveryValue <= 0 ||
                    order.RecoveryValue > order.BaseValue || order.StrippedValue < 0 ||
                    !Enum.IsDefined(order.Status) || order.ReservedTick < 0 || order.ReservedTick > state.Tick ||
                    order.DepartTick < order.ReservedTick || order.ArriveTick < order.DepartTick ||
                    order.RepairReadyTick < order.ArriveTick || order.CompletedTick < 0 || order.CompletedTick > state.Tick ||
                    order.InsurancePolicyId < 0) return false;
                if (order.StrippedSlots is { } slots &&
                    (slots.Count > 8 || slots.Any(slot => !DomainGuard.IsDefined(slot)) ||
                     slots.Distinct().Count() != slots.Count)) return false;
                if (order.Status == HullRecoveryStatus.Completed && order.CompletedTick < order.RepairReadyTick) return false;
            }
        }

        if (state.BeaconShortcuts is { } shortcuts)
        {
            if (shortcuts.Count > 32) return false;
            var pairs = new HashSet<int>();
            foreach (var shortcut in shortcuts)
                if (shortcut is null || !Valid(shortcut.A) || !Valid(shortcut.B) || shortcut.A.Value >= shortcut.B.Value ||
                    shortcut.SurveyedTick < 0 || shortcut.SurveyedTick > state.Tick ||
                    shortcut.Licensee is { } licensee && (licensee == Banner.Freehold || !DomainGuard.IsDefined(licensee)) ||
                    !pairs.Add(shortcut.A.Value * Catalog.SectorCount + shortcut.B.Value)) return false;
        }

        if (state.VolatileSiteRecoveries is { } volatileRecoveries)
        {
            if (volatileRecoveries.Count > 64) return false;
            var ids = new HashSet<int>();
            foreach (var record in volatileRecoveries)
                if (record is null || record.Id <= 0 || record.Id > state.NextVolatileRecoveryId || !ids.Add(record.Id) ||
                    record.SiteId <= 0 || !Valid(record.Sector) || record.TriggeredTick < 0 ||
                    record.TriggeredTick > state.Tick || record.ReadyTick < record.TriggeredTick || record.Damage < 0) return false;
        }

        if (state.DistressSurvivors is { } survivors)
        {
            if (survivors.Count > 64) return false;
            var sites = new HashSet<int>();
            foreach (var record in survivors)
                if (record is null || record.SiteId <= 0 || !sites.Add(record.SiteId) || !Valid(record.Sector) ||
                    !Enum.IsDefined(record.Status) || record.Survivors < 0 || record.CargoExposed < 0 ||
                    record.CargoRecovered < 0 || record.CargoRecovered > record.CargoExposed ||
                    !DomainGuard.IsDefined(record.Sponsor) || record.UpdatedTick < 0 || record.UpdatedTick > state.Tick ||
                    record.ResolvedTick < 0 || record.ResolvedTick > state.Tick ||
                    record.ResolvedTick > 0 && record.ResolvedTick < record.UpdatedTick) return false;
        }

        if (state.SiteLabs is { } labs)
        {
            if (labs.Count > 16) return false;
            var sectors = new HashSet<int>();
            foreach (var lab in labs)
                if (lab is null || !Valid(lab.Sector) || !sectors.Add(lab.Sector.Value) || lab.SiteId <= 0 ||
                    lab.EstablishedTick < 0 || lab.EstablishedTick > state.Tick) return false;
        }

        if (state.IceOutpostDeliveries is { } deliveries)
        {
            if (deliveries.Count > 32) return false;
            var sites = new HashSet<int>();
            foreach (var delivery in deliveries)
                if (delivery is null || delivery.SiteId <= 0 || !sites.Add(delivery.SiteId) ||
                    !Valid(delivery.Refinery) || delivery.Units <= 0 || delivery.Tick < 0 || delivery.Tick > state.Tick)
                    return false;
        }

        if (state.ArtifactRecoveryClaims is { } artifactClaims)
        {
            if (artifactClaims.Count > 32) return false;
            var ids = new HashSet<int>();
            var openRelics = new HashSet<RelicKind>();
            foreach (var claim in artifactClaims)
            {
                if (claim is null || claim.Id <= 0 || claim.Id > state.NextArtifactClaimId || !ids.Add(claim.Id) ||
                    !Enum.IsDefined(claim.Relic) || !Enum.IsDefined(claim.Host) || claim.Host == ArtifactHostKind.Ship ||
                    !Valid(claim.Sector) || !Enum.IsDefined(claim.Status) || !DomainGuard.IsDefined(claim.Claimant) ||
                    claim.ClaimedTick < 0 || claim.ClaimedTick > state.Tick ||
                    claim.RecoveredTick < 0 || claim.RecoveredTick > state.Tick ||
                    claim.RecoveredSector is { } recovered && !Valid(recovered)) return false;
                if (claim.Status == ArtifactRecoveryStatus.Open)
                {
                    if (!openRelics.Add(claim.Relic)) return false;
                    if (state.Exploration?.Relics is { } carried && carried.Contains(claim.Relic)) return false;
                    if (state.ArtifactPlacements?.Any(placement => placement.Relic == claim.Relic) == true) return false;
                }
                if (claim.Status == ArtifactRecoveryStatus.Recovered &&
                    (claim.RecoveredSector is null || claim.RecoveredTick < claim.ClaimedTick)) return false;
            }
        }
        return true;
    }

    private static bool NonNegativeLoad(Load load) =>
        load.Ore >= 0 && load.Silica >= 0 && load.Ice >= 0 && load.Alloy >= 0 && load.Cells >= 0 && load.Relics >= 0;

}

using System.Text.Json.Serialization;

namespace FarClaim.Core;

public enum PostingDuty { AssayTender, PacketCarrier, Escort }
public enum PostingOutcome { Completed, Resumed, SiteLost, SurveyExhausted, Emergency, Lost }
public readonly record struct PostingOffer(PostingDuty Duty, SectorId Source, SectorId Depot, Material Material,
    int Hops, int Seconds, int SamplePay, RockId? Survey = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ShipId? Ward = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] CaptainCertificate? RequiredCertificate = null);
public sealed record CrewPosting(PostingOffer Offer, long Until, bool SampleAboard = false, bool Filed = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Order? Retained = null);
public sealed record PostingResult(PostingDuty Duty, PostingOutcome Outcome, long At);
public readonly record struct SurveyBulletin(SectorId Site, RockId Seam, Material Trace);

public sealed partial class Campaign
{
    public SurveyBulletin? PostedSurveyAt(SectorId depot)
    {
        foreach (var ship in State.Ships)
            if (ship.Alive && ship.Posting is { Offer.Duty: PostingDuty.AssayTender } posting &&
                posting.Offer.Depot == depot && posting.Offer.Survey is { } seam && State.Tick < posting.Until &&
                At(depot).Port?.Owner == ship.Banner && At(posting.Offer.Source).Rocks.Any(rock => rock.Id == seam && rock.TraceRemaining > 0))
                return new(posting.Offer.Source, seam, posting.Offer.Material);
        return null;
    }

    public PostingOffer? QuotePosting(ShipId id, PostingDuty duty)
    {
        PostingOffer? best = null;
        var score = int.MinValue;
        foreach (var (offer, priority) in PostingCandidates(id, duty))
        {
            if (priority <= score) continue;
            best = offer;
            score = priority;
        }
        return best;
    }

    public PostingOffer? QuoteSpecializedPosting(ShipId id, PostingDuty duty, CaptainCertificate certificate)
    {
        if (!Enum.IsDefined(certificate)) return null;
        var baseOffer = QuotePosting(id, duty);
        if (baseOffer is not { } offer) return null;
        var appropriate = duty switch
        {
            PostingDuty.Escort => certificate is CaptainCertificate.Military or CaptainCertificate.Freight,
            PostingDuty.AssayTender => certificate is CaptainCertificate.Survey or CaptainCertificate.Engineering,
            PostingDuty.PacketCarrier => certificate is CaptainCertificate.Freight or CaptainCertificate.Military,
            _ => false
        };
        if (!appropriate) return null;
        if (Find(id) is not { } ship || !CertifiedFor(CaptainOf(ship), certificate)) return null;
        var premium = duty == PostingDuty.Escort ? 20 : 10;
        if (HasActivePrivilege(Branch.Transit) && duty == PostingDuty.PacketCarrier) premium += 5;
        return offer with
        {
            RequiredCertificate = certificate,
            SamplePay = Math.Min(65, offer.SamplePay + premium)
        };
    }

    // Every open posting of one duty for this crew, in a fixed order, with its
    // priority. QuotePosting keeps the first highest-priority candidate.
    private IEnumerable<(PostingOffer Offer, int Priority)> PostingCandidates(ShipId id, PostingDuty duty)
    {
        if (!Enum.IsDefined(duty) || Find(id) is not { Banner: Banner.Freehold, Alive: true, Posting: null, Freight: null,
            Withdrawal: null, Shipment: null } ship || ship.Id == State.Flagship || ship.Crew < ship.RequiredCrew ||
            ship.Cargo.Total != 0 || State.Progress.Delivered < 18 ||
            !State.Ships.Any(worker => worker.Alive && worker.Banner == Banner.Freehold && worker.Id != State.Flagship && worker.Deliveries > 0))
            yield break;
        var launch = ship.TransitSeconds > 0 ? ship.Next : ship.Sector;
        if (duty == PostingDuty.AssayTender && ship.Fit.Scanner != Module.SurveyArray ||
            duty == PostingDuty.PacketCarrier && ship.Hull != Hull.Hauler || duty == PostingDuty.Escort && !CanEscort(ship)) yield break;
        if (duty == PostingDuty.Escort)
        {
            foreach (var candidate in EscortPostingCandidates(ship, launch)) yield return candidate;
            yield break;
        }

        foreach (var portSector in State.Sectors)
        {
            var depot = portSector.Port;
            if (depot is not { Owner: Banner.Freehold } || !depot.Has(Facility.Relay) || AvailableCapacity(portSector.Id, false) == 0) continue;
            foreach (var source in State.Sectors)
            {
                if (source.Id == portSector.Id || !FindLane(launch, source.Id, ship.Banner, false, out _, out var pickup) ||
                    !FindLane(source.Id, portSector.Id, ship.Banner, false, out _, out var hops) || hops > 3 || pickup + hops > ship.Fuel)
                    continue;
                if (duty == PostingDuty.PacketCarrier)
                {
                    if (source.Port is not { Owner: Banner.Freehold, Stock.Cells: > 10 } || depot.Stock.Cells >= 20 ||
                        State.Ships.Any(other => other.Posting is { Offer.Duty: PostingDuty.PacketCarrier } prior && prior.Offer.Source == source.Id)) continue;
                    yield return (new(duty, source.Id, portSector.Id, Material.Cells, pickup + hops, 48, 0),
                        20 - depot.Stock.Cells - (pickup + hops) * 3);
                }
                else
                {
                    if (!MiningGroundAccessible(ship, source.Id) || FreeFunds(portSector.Id) < 65) continue;
                    var trace = source.Rocks.Find(rock => rock.Scanned && rock.TraceRemaining > 0 && rock.Units > 0);
                    if (trace is null) continue;
                    yield return (new(duty, source.Id, portSector.Id, Catalog.Sector(source.Id).Trace, pickup + hops, 55, 65, trace.Id),
                        trace.Grade * 3 - (pickup + hops) * 4);
                }
            }
        }
    }

    private ActionResult StartRegionalPosting(ShipId id, PostingOffer terms)
    {
        if (Find(id) is not { } ship) return ActionResult.Reject("Select a living crew ship.");
        var standard = PostingCandidates(id, terms.Duty).Any(candidate => candidate.Offer == terms);
        var specialized = terms.RequiredCertificate is { } required && QuoteSpecializedPosting(id, terms.Duty, required) == terms;
        if (!standard && !specialized)
            return ActionResult.Reject("The posting changed or this crew cannot carry it. Review access, cargo and fitting.");
        if (terms.RequiredCertificate is { } certificate && !CertifiedFor(CaptainOf(ship), certificate))
            return ActionResult.Reject($"{ship.Name} needs a {CertificateLabel(certificate)}-certified captain for this posting.");
        var current = terms;
        ship.Posting = new(current, State.Tick + current.Seconds * TicksPerSecond);
        if (current.Duty == PostingDuty.Escort) StartEscortPosting(ship, current);
        ship.Assault = null;
        ship.Status = $"Reporting to {Catalog.Sector(current.Source).Name} for the posting";
        return ActionResult.Accept($"{ship.Name} posted from {Catalog.Sector(terms.Source).Name} to {Catalog.Sector(terms.Depot).Name}.");
    }

    private ActionResult FinishPosting(ShipId id)
    {
        if (Find(id) is not { Alive: true, Banner: Banner.Freehold, Posting: { } posting } ship)
            return ActionResult.Reject("Select an active crew posting.");
        if (State.Tick < posting.Until || ship.TransitSeconds != 0 || ship.Shipment is not null || posting.SampleAboard && !posting.Filed)
            return ActionResult.Reject("Finish the minimum posting and close out the cargo before resuming.");
        ClosePosting(ship, PostingOutcome.Resumed);
        return ActionResult.Accept($"{ship.Name} resumed its standing order.");
    }

    public bool HasCompletedCrewPosting(PostingDuty duty) =>
        Enum.IsDefined(duty) && ((State.CharterRewards?.CompletedPostingMask ?? 0) & (1u << (int)duty)) != 0;

    private void ClosePosting(Ship ship, PostingOutcome outcome)
    {
        if (ship.Posting is not { } posting) return;
        if (posting.Retained is { } retained)
        {
            if (ship.CrewUnpaid) ship.UnpaidOrder = retained;
            else ship.Order = retained;
        }
        ship.LastPosting = new(posting.Offer.Duty, outcome, State.Tick);
        if (posting.Filed && outcome is PostingOutcome.Completed or PostingOutcome.Resumed)
        {
            var rewards = State.CharterRewards ??= new();
            rewards.CompletedPostingMask |= 1u << (int)posting.Offer.Duty;
        }
        ship.Posting = null;
        ship.Status = outcome is PostingOutcome.Completed or PostingOutcome.Resumed ? "Returning to standing duty" :
            $"Posting ended · {outcome}";
        if (outcome is not (PostingOutcome.Completed or PostingOutcome.Resumed))
            Report($"{ship.Name} posting ended: {outcome}.", NoticeKind.Alert);
    }

    private bool HasPacketPriority(Ship ship) => ship is { Alive: true, Withdrawal: null, Posting.Offer.Duty: PostingDuty.PacketCarrier };

    private void RunPosting(Ship ship, CrewPosting posting, long clock)
    {
        var offer = posting.Offer;
        if (At(offer.Depot).Port is not { Owner: Banner.Freehold } depot ||
            offer.Duty == PostingDuty.PacketCarrier && At(offer.Source).Port is not { Owner: Banner.Freehold } ||
            offer.Duty == PostingDuty.AssayTender && !posting.SampleAboard && !posting.Filed && !MiningGroundAccessible(ship, offer.Source))
        {
            ClosePosting(ship, PostingOutcome.SiteLost);
            return;
        }
        if (offer.Duty == PostingDuty.Escort)
        {
            RunEscortPosting(ship, posting, depot);
            return;
        }
        if (offer.Duty == PostingDuty.PacketCarrier)
        {
            if (State.Tick >= posting.Until && ship.Shipment is null && ship.Cargo.Total == 0)
            {
                ClosePosting(ship, PostingOutcome.Completed);
                return;
            }
            RunPacket(ship, offer, clock);
            return;
        }
        if (posting.Filed)
        {
            if (State.Tick >= posting.Until) ClosePosting(ship, PostingOutcome.Completed);
            else Wait(ship, "Sample filed · assay posting continues until its term ends");
            return;
        }
        if (!posting.SampleAboard)
        {
            if (State.Tick >= posting.Until)
            {
                ClosePosting(ship, PostingOutcome.SurveyExhausted);
                return;
            }
            if (!Move(ship, offer.Source)) return;
            var rock = At(offer.Source).Rocks.Find(item => item.Id == offer.Survey && item.Scanned && item.TraceRemaining > 0 && item.Units > 0);
            if (rock is null) { ClosePosting(ship, PostingOutcome.SurveyExhausted); return; }
            rock.TraceRemaining--;
            Extract(At(offer.Source), rock, 1, ship.Position);
            ship.Cargo = ship.Cargo.Add(offer.Material, 1);
            ship.Posting = posting with { SampleAboard = true };
            ship.Status = $"Assayed sample for {Catalog.Sector(offer.Depot).Name}";
            return;
        }

        if (!Move(ship, offer.Depot)) return;
        if (AvailableCapacity(offer.Depot, false) < 1 || FreeFunds(offer.Depot) < offer.SamplePay ||
            (long)Credits + offer.SamplePay > int.MaxValue)
        {
            Wait(ship, "Sample waiting for funded depot space");
            return;
        }
        if (ship.Cargo[offer.Material] == 0) { ClosePosting(ship, PostingOutcome.SurveyExhausted); return; }
        ship.Cargo = ship.Cargo.Add(offer.Material, -1);
        depot.Stock = depot.Stock.Add(offer.Material, 1);
        RecordStockFlow(depot, offer.Material, StockPool.Depot, 1);
        depot.Funds -= offer.SamplePay;
        Of(ship.Banner).Credits += offer.SamplePay;
        RecordEconomy(EconomyEntryKind.Services, offer.Depot, ship.Banner, EconomyAccount.Exchange,
            EconomyAccount.Faction, offer.SamplePay, ship: ship.Id);
        RecordEconomy(EconomyEntryKind.DepotTransfer, offer.Depot, ship.Banner, EconomyAccount.Vessel,
            EconomyAccount.Depot, material: offer.Material, units: 1, ship: ship.Id);
        State.Progress.Assayed++;
        CreditOfficerTask(ship, OfficerTask.Assay, $"assay:{offer.Source.Value}:{State.Tick}",
            1, $"Filed assay sample at {Catalog.Sector(offer.Depot).Name}");
        State.Progress.Delivered++;
        Of(ship.Banner).Shipped++;
        ship.Deliveries++;
        ship.TonsDelivered++;
        RecordFirstAutonomousDelivery(ship, offer.Depot);
        ship.LifetimeMargin += offer.SamplePay;
        ship.Posting = posting with { SampleAboard = false, Filed = true };
        ship.Status = $"Sample filed · {offer.SamplePay} cr paid from depot treasury";
    }

    private void RunPacket(Ship ship, PostingOffer offer, long clock)
    {
        var retained = ship.Order;
        ship.Order = new(Duty.Haul, offer.Source, offer.Depot, Material.Cells, StockTarget: 20);
        try
        {
            var delivered = ship.TonsDelivered;
            if (ship.Shipment is { } cargo) Carry(ship, cargo, clock);
            else HaulOrder(ship, clock);
            if (ship.TonsDelivered > delivered && ship.Posting is { Filed: false } posting)
                ship.Posting = posting with { Filed = true };
        }
        finally { ship.Order = retained; }
    }
}

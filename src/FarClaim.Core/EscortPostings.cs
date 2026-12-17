namespace FarClaim.Core;

// Research note 09: an escort posting. A free armed crew takes a term
// shielding an unescorted Freehold hauler on its own route. The escort runs
// the ordinary named-ward escort order, so ward cover, interception and raider
// screening all apply, and its standing order is retained and restored when
// the posting closes. The receiving depot pays a fee for a completed term.
public sealed partial class Campaign
{
    public const int EscortPostingSeconds = 60;
    public const int EscortPostingPay = 40;
    private const int EscortPostingGraceSeconds = 60;

    private bool EscortedByAnyone(Ship ward) =>
        State.Ships.Any(escort => escort.Alive && escort.Order.Ward == ward.Id ||
            escort.Posting is { Offer: { Duty: PostingDuty.Escort, Ward: { } named } } && named == ward.Id);

    private PostingOffer? QuoteEscortPosting(Ship ship, SectorId launch)
    {
        PostingOffer? best = null;
        var score = int.MinValue;
        foreach (var ward in State.Ships)
        {
            if (ward is not { Alive: true, Banner: Banner.Freehold, Posting: null, Withdrawal: null } || ward.Id == State.Flagship ||
                ward.Order.Duty != Duty.Haul || ward.Order.Source == ward.Order.Destination || !CanWard(ship, ward) ||
                EscortedByAnyone(ward)) continue;
            var depotId = ward.Order.Destination;
            if (At(depotId).Port is not { Owner: Banner.Freehold } depot || !depot.Has(Facility.Relay) ||
                FreeFunds(depotId) < EscortPostingPay) continue;
            var at = ward.TransitSeconds > 0 ? ward.Next : ward.Sector;
            if (!FindLane(launch, at, ship.Banner, true, out _, out var pickup) ||
                !FindLane(ward.Order.Source, depotId, ship.Banner, true, out _, out var hops) ||
                pickup + hops > ship.Fuel) continue;
            // Loaded holds and closer wards first; the lowest ship id wins a tie.
            var priority = ward.Cargo.Total * 2 + hops * 3 - pickup * 4;
            if (priority <= score) continue;
            best = new(PostingDuty.Escort, ward.Order.Source, depotId, ward.Order.Material, Math.Max(1, pickup + hops),
                EscortPostingSeconds, EscortPostingPay, Ward: ward.Id);
            score = priority;
        }
        return best;
    }

    private static void StartEscortPosting(Ship ship, PostingOffer offer)
    {
        ship.Posting = ship.Posting! with { Retained = ship.Order };
        ship.Order = new(Duty.Escort, offer.Source, offer.Depot, offer.Material, Ward: offer.Ward);
        ship.WardReadyTick = 0;
    }

    private void RunEscortPosting(Ship ship, CrewPosting posting, Port depot)
    {
        var offer = posting.Offer;
        if (offer.Ward is not { } id || Find(id) is not { } ward || !CanEscort(ship) || !CanWard(ship, ward) ||
            ship.Order.Ward != id)
        {
            ClosePosting(ship, PostingOutcome.SiteLost);
            return;
        }
        RunNamedEscort(ship, id);
        if (State.Tick < posting.Until) return;
        var together = ship.TransitSeconds == 0 && ward.TransitSeconds == 0 && ship.Sector == ward.Sector;
        if (!together)
        {
            if (State.Tick >= posting.Until + EscortPostingGraceSeconds * TicksPerSecond)
                ClosePosting(ship, PostingOutcome.SiteLost);
            return;
        }
        var fee = Math.Clamp(Math.Min(offer.SamplePay, FreeFunds(offer.Depot)), 0, Math.Max(0, int.MaxValue - Credits));
        if (fee > 0)
        {
            depot.Funds -= fee;
            Of(ship.Banner).Credits += fee;
            RecordEconomy(EconomyEntryKind.Services, offer.Depot, ship.Banner, EconomyAccount.Exchange,
                EconomyAccount.Faction, fee, ship: ship.Id);
            ship.LifetimeMargin += fee;
        }
        ship.Posting = posting with { Filed = true };
        ClosePosting(ship, PostingOutcome.Completed);
        ship.Status = $"Escort term complete · {fee} cr paid by {Catalog.Sector(offer.Depot).Name}";
    }

    private static void ValidateEscortPostings(CampaignState state)
    {
        foreach (var ship in state.Ships)
        {
            if (ship.Posting is not { } posting) continue;
            var offer = posting.Offer;
            var invalid = offer.Duty == PostingDuty.Escort
                ? offer.Ward is not { } ward || ward == ship.Id || ward.Value < 1 || ward.Value >= state.NextShip ||
                    offer.Survey is not null || posting.SampleAboard ||
                    posting.Retained is not { } retained || !Valid(retained.Source) || !Valid(retained.Destination) ||
                    !Enum.IsDefined(retained.Duty) || retained.Duty == Duty.Found || !Enum.IsDefined(retained.Material) ||
                    retained.Ward == ship.Id || !ship.CrewUnpaid && ship.Order.Ward != ward
                : offer.Ward is not null || posting.Retained is not null;
            if (invalid) throw new InvalidDataException("Save has an invalid escort posting.");
        }
    }
}

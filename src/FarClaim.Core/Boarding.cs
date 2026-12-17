using System.Numerics;
using System.Text.Json.Serialization;

namespace FarClaim.Core;

public sealed record BoardShip(ShipId Target) : ShipSystemsCommand;
public sealed record BoardingParty(ShipId Source, ShipId Target, long StartedAt);

public sealed partial class CampaignState
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public BoardingParty? Boarding { get; set; }
}

public sealed partial class Campaign
{
    public const int BoardingTicks = 2 * TicksPerSecond;
    public const int BoardingRange = 240;

    // Contracted cargo, founding projects and crew postings have their own
    // settlement rules. Only an unencumbered prize can change registry.
    private bool CanBoard(Ship source, Ship target) =>
        source is { Alive: true, Docked: false, Crew: >= 2, TransitSeconds: 0 } &&
        target is { Alive: true, Docked: false, TransitSeconds: 0, FaultTicks: > 0, Freight: null, Posting: null,
            Order.Duty: not Duty.Found, Shipment: null, Withdrawal: null } &&
        source.Sector == target.Sector && Hostile(source.Banner, target.Banner) &&
        Vector2.DistanceSquared(source.Position, target.Position) <= BoardingRange * BoardingRange;

    public Ship? BoardingTarget()
    {
        if (State.Boarding is { } party) return Find(party.Target);
        var ship = Flagship;
        Ship? closest = null;
        var distance = float.MaxValue;
        foreach (var candidate in State.Ships)
        {
            if (candidate.FaultTicks < BoardingTicks || !CanBoard(ship, candidate)) continue;
            var range = Vector2.DistanceSquared(ship.Position, candidate.Position);
            if (range >= distance) continue;
            closest = candidate;
            distance = range;
        }
        return closest;
    }

    private ActionResult StartBoarding(ShipId id)
    {
        if (State.Boarding != null) return ActionResult.Reject("Boarding already underway.");
        if (Find(id) is not { } target || target.FaultTicks < BoardingTicks || !CanBoard(Flagship, target))
            return ActionResult.Reject("Bring two crew within 240 u of a hostile hull disabled for at least two seconds.");
        State.Boarding = new(State.Flagship, id, State.Tick);
        return ActionResult.Accept($"Boarding {target.Name}. Stay within 240 u for two seconds.");
    }

    private void StepBoarding()
    {
        if (State.Boarding is not { } party) return;
        var ship = Flagship;
        if (ship.Id != party.Source || Find(party.Target) is not { } target || !CanBoard(ship, target))
        {
            State.Boarding = null;
            Report("Boarding interrupted. Crew returned.", NoticeKind.Alert);
            return;
        }
        if (State.Tick - party.StartedAt < BoardingTicks) return;
        State.Boarding = null;
        ship.Crew--;
        Of(target.Banner).Losses++;
        AdjustStanding(target.Banner, StandingPerHullDestroyed, "Hull destroyed in boarding");
        target.Banner = Banner.Freehold;
        target.Crew = 1;
        target.Order = Order.StandbyAt(target.Sector);
        target.Voyage = Voyage.Idle;
        target.Assault = null;
        target.SuspendedOrder = null;
        target.ProspectingSector = null;
        target.Status = "Captured · prize crew aboard";
        if (ship.Banner == Banner.Freehold)
        {
            CreditOfficerTask(ship, OfficerTask.Defense, $"boarding:{target.Id.Value}:{State.Tick}",
                3, $"Captured {target.Name} in boarding action");
            if (CaptainOf(ship) is { } boardingCaptain)
                RecordCaptainQualification(boardingCaptain, CaptainCertificate.Military, ship.Id, target.Sector, 1,
                    $"boarding:{target.Id.Value}:{State.Tick}");
        }
        Report($"{target.Name} joined the fleet with one crew from {ship.Name}.", NoticeKind.Info);
    }
}

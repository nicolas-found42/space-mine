using System.Text.Json.Serialization;

namespace FarClaim.Core;

// Research notes 38 and 21: send an armed crew ship, or every armed hull of a
// squadron, after one named raider flotilla. The hunter keeps a patrol order
// pinned to the flotilla's current stop, so it chases the flotilla across the
// lanes and counts as screen defence when it catches up. The standing order it
// had before resumes once the flotilla is gone.
public sealed record HuntRaiderFleet(int Fleet, ShipId? Ship = null, SquadronId? Squadron = null) : FleetOrderCommand
{
    public override ActionResult ValidateShape() =>
        Fleet <= 0 ? ActionResult.Reject("Name a raider flotilla to hunt.")
        : (Ship is null) == (Squadron is null) ? ActionResult.Reject("Send either one ship or one squadron on the hunt.")
        : Ship is { Value: <= 0 } || Squadron is { Value: <= 0 } ? ActionResult.Reject("Unknown hunter.")
        : WellFormed;
}

// Sector is the stop the hunter's patrol order currently points at. A patrol
// order that no longer matches it means the player reassigned the ship.
public sealed record RaiderHunt(int Fleet, SectorId Sector);

public sealed partial class Ship
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public RaiderHunt? Hunt { get; set; }
}

public sealed partial class Campaign
{
    private static readonly string[] FlotillaNames =
    [
        "Ash Wake", "Red Tithe", "Hollow Teeth", "Cold Lantern", "Iron Psalm", "Last Ledger", "Grey Hook", "Ninth Toll"
    ];

    public RaiderFleet? FindRaiderFleet(int id) => State.RaiderFleets?.Find(fleet => fleet.Id == id);

    public static string RaiderFleetLabel(RaiderFleet fleet) =>
        $"{FlotillaNames[(fleet.Id - 1) % FlotillaNames.Length]} · {Catalog.Faction(fleet.Banner).Name} flotilla {fleet.Id}";

    public string RaiderHuntLabel(int fleet) =>
        FindRaiderFleet(fleet) is { } target ? RaiderFleetLabel(target) : $"flotilla {fleet}";

    public static bool CanHunt(Ship ship) =>
        ship is { Alive: true, Banner: Banner.Freehold, Hull: Hull.Escort or Hull.Frigate or Hull.Capital } &&
        ship.Crew >= ship.RequiredCrew;

    private bool CanSendHunter(Ship ship, ShipId id) => id != State.Flagship && CanHunt(ship);

    public IEnumerable<Ship> RaiderHunters(int fleet) =>
        State.Ships.Where(ship => ship.Alive && ship.Hunt?.Fleet == fleet);

    private static Order HuntOrder(SectorId sector) => new(Duty.Patrol, sector, sector);

    private ActionResult IssueRaiderHunt(HuntRaiderFleet command)
    {
        if (FindRaiderFleet(command.Fleet) is not { } fleet)
            return ActionResult.Reject("That raider flotilla is no longer on the chart.");
        var label = RaiderFleetLabel(fleet);
        if (command.Ship is { } id)
        {
            if (Find(id) is not { } ship || !CanSendHunter(ship, id))
                return ActionResult.Reject("Send a crewed Freehold escort, frigate or capital on the hunt.");
            var sent = SendHunter(ship, fleet);
            return sent.Ok ? ActionResult.Accept($"{ship.Name} is hunting {label} at {Catalog.Sector(fleet.Position).Name}.") : sent;
        }

        if (FindSquadron(command.Squadron!.Value) is not { } squad)
            return ActionResult.Reject("Squadron not found.");
        var hunters = 0;
        foreach (var member in squad.Members)
            if (Find(member) is { } ship && CanSendHunter(ship, ship.Id) && SendHunter(ship, fleet).Ok)
                hunters++;
        return hunters == 0
            ? ActionResult.Reject($"Squadron '{squad.Name}' has no crewed armed hull free to hunt.")
            : ActionResult.Accept($"Squadron '{squad.Name}' sent {hunters} hull(s) after {label}.");
    }

    private ActionResult SendHunter(Ship ship, RaiderFleet fleet)
    {
        var order = HuntOrder(fleet.Position);
        if (ship.Order != order)
        {
            var result = OrderShip(ship.Id, order, temporary: true);
            if (!result.Ok) return result;
        }
        ship.Hunt = new(fleet.Id, fleet.Position);
        ship.Status = $"Hunting {RaiderFleetLabel(fleet)}";
        return ActionResult.Accept(ship.Name);
    }

    private void StepRaiderHunts()
    {
        foreach (var ship in State.Ships)
        {
            if (ship.Hunt is not { } hunt) continue;
            if (!ship.Alive || ship.Id == State.Flagship || ship.Banner != Banner.Freehold)
            {
                ship.Hunt = null;
                continue;
            }
            if (ship.Withdrawal is not null) continue;
            if (ship.Order != HuntOrder(hunt.Sector))
            {
                // The player gave the ship another order: the hunt is over and
                // the new order keeps whatever it suspended.
                ship.Hunt = null;
                continue;
            }
            if (FindRaiderFleet(hunt.Fleet) is { } fleet)
            {
                if (fleet.Position == hunt.Sector) continue;
                ship.Order = HuntOrder(fleet.Position);
                ship.Hunt = hunt with { Sector = fleet.Position };
                ship.WatchSeconds = 0;
                if (ship.TransitSeconds == 0) ship.Voyage = Voyage.Departing;
                continue;
            }
            EndRaiderHunt(ship, hunt);
        }
    }

    private void EndRaiderHunt(Ship ship, RaiderHunt hunt)
    {
        ship.Hunt = null;
        var resume = ship.SuspendedOrder;
        ship.SuspendedOrder = null;
        ship.Voyage = Voyage.Idle;
        ship.WatchSeconds = 0;
        if (resume is { } next && ship.Crew >= ship.RequiredCrew && next.Autonomy.ValidFor(next))
        {
            SetStandingOrder(ship, next);
            if (IsRestoredOrderValid(ship))
            {
                ship.Status = $"Hunt over · flotilla {hunt.Fleet} gone · resumed {next.Duty.ToString().ToLowerInvariant()} duty";
                Report($"{ship.Name} ended the hunt for flotilla {hunt.Fleet} and resumed its standing order.", NoticeKind.Info);
                return;
            }
        }
        SetStandingOrder(ship, Order.StandbyAt(ship.Sector));
        ship.Status = $"Hunt over · flotilla {hunt.Fleet} gone · standing by";
        Report($"{ship.Name} ended the hunt for flotilla {hunt.Fleet} and is standing by.", NoticeKind.Info);
    }

    private string? HuntStatus(Ship ship, SectorId at) =>
        ship.Hunt is { } hunt && FindRaiderFleet(hunt.Fleet) is { } fleet
            ? $"Hunting {RaiderFleetLabel(fleet)} at {Catalog.Sector(at).Name}"
            : null;

    private static void ValidateRaiderHunts(CampaignState state)
    {
        foreach (var ship in state.Ships)
            if (ship.Hunt is { } hunt && (ship.Id == state.Flagship || ship.Banner != Banner.Freehold || hunt.Fleet <= 0 ||
                hunt.Fleet > state.NextRaiderFleetId || !Valid(hunt.Sector)))
                throw new InvalidDataException("Invalid raider hunt.");
    }
}

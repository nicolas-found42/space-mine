using System.Text.Json.Serialization;

namespace FarClaim.Core;

public sealed record SoloRunReceipt(ShipId Ship, SectorId Source, SectorId Destination, Material Material,
    int Units, int FuelHops, int WaitingSeconds, int BookedSeconds, int Margin, long DeliveredAt);

public sealed partial class CampaignState
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SoloRunReceipt? FirstSoloRun { get; set; }
}

public sealed partial class Campaign
{
    private const int Charter_ConvoyThreshold = 120;
    private const int Charter_FeederThreshold = 24;

    private void RecordCharterFeederTransfer(int units)
    {
        var progress = State.CharterRewards ??= new();
        progress.FeederTons = Math.Min(Charter_FeederThreshold, progress.FeederTons + units);
    }

    private void RecordCharterSquadronDelivery(Ship ship, int units)
    {
        if (ship.Banner != Banner.Freehold || State.CharterRewards?.SquadronTons >= Charter_ConvoyThreshold ||
            ship.Posting is not null || ship.Order.Duty != Duty.Haul || State.Squadrons is not { Count: > 0 } squadrons)
            return;
        foreach (var squadron in squadrons)
        {
            if (squadron.StandingOrder != ship.Order || !squadron.Members.Contains(ship.Id)) continue;
            if (!squadron.Members.Any(member => member != ship.Id &&
                Find(member) is { Alive: true, Banner: Banner.Freehold, CrewUnpaid: false } partner &&
                partner.Crew >= partner.RequiredCrew && partner.Order == squadron.StandingOrder)) continue;
            var progress = State.CharterRewards ??= new();
            progress.SquadronTons = Math.Min(Charter_ConvoyThreshold, progress.SquadronTons + units);
            return;
        }
    }

    private void RecordCharterTacticalSupport(Ship ship)
    {
        if (ship.Banner != Banner.Freehold || State.CharterRewards?.TacticalSupport == true) return;
        (State.CharterRewards ??= new()).TacticalSupport = true;
    }

    private bool WantsSoloRunReceipt(Ship ship) => State.FirstSoloRun is null && ship.Banner == Banner.Freehold &&
        ship.Id != State.Flagship && ship.Order.Duty == Duty.Haul && ship.Posting is null;

    private static void WaitForBookedRoute(Ship ship, string message)
    {
        if (ship.Shipment is { RecordSoloRun: true } shipment)
            ship.Shipment = shipment with { WaitingSeconds = shipment.WaitingSeconds + 1 };
        Wait(ship, message);
    }

    private void RecordSoloRunShipment(Ship ship, Shipment shipment, long clock)
    {
        if (!shipment.RecordSoloRun || State.FirstSoloRun is not null) return;
        State.FirstSoloRun = new(ship.Id, shipment.Origin, shipment.Destination, shipment.Material, shipment.Units,
            shipment.FuelHops, shipment.WaitingSeconds, (int)(clock - shipment.BookedAt),
            shipment.Payout - shipment.BuyCost, State.Tick);
        Report($"{ship.Name} filed its first solo freight receipt. Review the Transit charter desk or assign another run.",
            NoticeKind.Claim);
    }

    public int CompletedSquadronTons => State.CharterRewards?.SquadronTons ?? 0;
    public int CompletedFeederTons => State.CharterRewards?.FeederTons ?? 0;
}

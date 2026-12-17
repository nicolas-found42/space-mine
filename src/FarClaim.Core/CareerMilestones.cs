using System.Text.Json.Serialization;

namespace FarClaim.Core;

public sealed record CareerLandmark(long Tick, SectorId Sector,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ShipId? Carrier = null);
public sealed record CareerBottleneck(long Tick, SectorId Sector, CorridorCrisisKind Crisis);
public sealed record CareerHullLoss(long Tick, SectorId Sector, Hull Hull);
public sealed record CareerMilestones(CareerLandmark? FirstSalvage = null, CareerLandmark? FirstAutonomousDelivery = null,
    CareerBottleneck? LastBottleneckResolved = null, CareerHullLoss? LargestHullLost = null);

public sealed partial class CampaignState
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CareerMilestones? CareerMilestones { get; set; }
}

public sealed partial class Campaign
{
    private void RecordFirstCareerSalvage(SectorId sector)
    {
        if (State.Progress.Won || State.CareerMilestones?.FirstSalvage is not null) return;
        State.CareerMilestones = (State.CareerMilestones ?? new()) with { FirstSalvage = new(State.Tick, sector) };
    }

    private void RecordFirstAutonomousDelivery(Ship ship, SectorId sector)
    {
        if (State.Progress.Won || ship.Banner != Banner.Freehold || ship.Id == State.Flagship ||
            State.CareerMilestones?.FirstAutonomousDelivery is not null) return;
        State.CareerMilestones = (State.CareerMilestones ?? new()) with { FirstAutonomousDelivery = new(State.Tick, sector, ship.Id) };
    }

    private void RecordCareerBottleneck(CorridorCrisisState crisis)
    {
        if (State.Progress.Won) return;
        var target = new SectorId(crisis.JammedSector < 0 ? crisis.TargetSectorA : crisis.JammedSector);
        if (!Valid(target)) return;
        State.CareerMilestones = (State.CareerMilestones ?? new()) with
        {
            LastBottleneckResolved = new(State.Tick, target, crisis.ActiveKind)
        };
    }

    private void RecordCareerHullLoss(Ship ship)
    {
        if (State.Progress.Won || ship.Banner != Banner.Freehold ||
            State.CareerMilestones?.LargestHullLost is { } prior &&
            Catalog.Ship(prior.Hull).Mass >= Catalog.Ship(ship.Hull).Mass) return;
        State.CareerMilestones = (State.CareerMilestones ?? new()) with { LargestHullLost = new(State.Tick, ship.Sector, ship.Hull) };
    }

    private static bool ValidCareerMilestones(CareerMilestones? milestones, long asOf)
    {
        if (milestones is null) return true;
        bool ValidEvent(long tick, SectorId sector) => tick >= 0 && tick <= asOf && Valid(sector);
        return (milestones.FirstSalvage is not { } salvage || ValidEvent(salvage.Tick, salvage.Sector)) &&
            (milestones.FirstAutonomousDelivery is not { } delivery || ValidEvent(delivery.Tick, delivery.Sector)) &&
            (milestones.LastBottleneckResolved is not { } bottleneck ||
                Enum.IsDefined(bottleneck.Crisis) && ValidEvent(bottleneck.Tick, bottleneck.Sector)) &&
            (milestones.LargestHullLost is not { } loss ||
                Enum.IsDefined(loss.Hull) && ValidEvent(loss.Tick, loss.Sector));
    }
}

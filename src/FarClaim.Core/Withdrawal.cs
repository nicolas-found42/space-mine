using System.Numerics;

namespace FarClaim.Core;

public enum WithdrawalPhase { Approach, Spooling, InLane, AtYard, WaitingForFuel, WaitingForLane, YardLost }
public sealed record Withdrawal(SectorId Yard, SectorId Hop, WithdrawalPhase Phase, long ReadyAt, bool Extended = false);

public sealed partial class Campaign
{
    private const int SpoolDuration = 2 * TicksPerSecond;
    private const int GateApproachRadius = 174;

    public SectorId? FindWithdrawalYard(Ship ship, SectorId? exclude = null)
    {
        var covered = HasWithdrawalCover(ship);
        var safe = FindReachableWithdrawalYard(ship, exclude, covered);
        return safe ?? (IsLoadedConvoy(ship) ? FindReachableWithdrawalYard(ship, exclude, covered: false, dangerous: true) : null);
    }

    private SectorId? FindReachableWithdrawalYard(Ship ship, SectorId? exclude, bool covered, bool dangerous = false)
    {
        SectorId? yard = null;
        var cost = int.MaxValue;
        var from = ship.TransitSeconds > 0 ? ship.Next : ship.Sector;
        foreach (var sector in State.Sectors)
        {
            if (sector.Id == exclude || !IsRepairYard(sector.Id, ship.Banner) ||
                !FindLane(from, sector.Id, ship.Banner, dangerous, Span<SectorId>.Empty, out _, out var hops,
                    coveredDeparture: covered) || hops >= cost) continue;
            yard = sector.Id;
            cost = hops;
        }
        return yard;
    }

    private static bool IsLoadedConvoy(Ship ship) => ship.Cargo.Total > 0 &&
        (ship.Order.Duty == Duty.Haul || ship.Freight is { Phase: FreightPhase.Loaded });

    private bool HasWithdrawalCover(Ship ship) => IsLoadedConvoy(ship) && ship.TransitSeconds == 0 &&
        State.Ships.Any(escort => escort.Order is { Duty: Duty.Escort, Ward: { } ward } && ward == ship.Id &&
            escort.Fuel > 0 && escort.Shipment is null && escort.Freight is null && escort.Posting is null &&
            AssessWard(escort).Condition is WardCondition.Ready or WardCondition.Recovering);

    private void DivertDamagedConvoy(Ship ship)
    {
        if (ship.Id == State.Flagship || ship.Banner != Banner.Freehold || ship.Withdrawal is not null ||
            ship.HitPoints > .35f * ship.MaximumHull || !IsLoadedConvoy(ship) ||
            FindWithdrawalYard(ship) is not { } yard || !BeginWithdrawal(Banner.Freehold, ship.Id, yard).Ok) return;
        Report($"{ship.Name} is limping toward {Catalog.Sector(yard).Name}. Cargo and standing order retained.", NoticeKind.Alert);
    }

    public bool IsHostedYard(SectorId at) => Valid(at) && At(at).Port is { Owner: not Banner.Freehold, Integrity: > 0 } port &&
        port.Has(Facility.Shipyard) && Accessible(Banner.Freehold, at) && !State.Sectors.Any(sector =>
            sector.Port is { Owner: Banner.Freehold, Integrity: > 0 } own && own.Has(Facility.Shipyard));

    private bool IsRepairYard(SectorId at, Banner owner) => Valid(at) && At(at).Port is { Integrity: > 0 } port &&
        port.Has(Facility.Shipyard) && (port.Owner == owner || owner == Banner.Freehold && IsHostedYard(at));

    private ActionResult BeginWithdrawal(Banner banner, ShipId id, SectorId yard)
    {
        if (Find(id) is not { Alive: true } ship || ship.Id == State.Flagship || ship.Banner != banner ||
            ship.Crew < ship.RequiredCrew || !IsRepairYard(yard, banner))
            return ActionResult.Reject("Select a crew ship and an available repair yard.");
        if (ship.Withdrawal is { } current && current.Yard == yard && current.Phase != WithdrawalPhase.YardLost)
            return ActionResult.Reject("That withdrawal is already active.");
        ClosePosting(ship, PostingOutcome.Emergency);
        ship.Assault = null;
        ship.Withdrawal = new(yard, ship.Next, ship.TransitSeconds > 0 ? WithdrawalPhase.InLane : WithdrawalPhase.Approach,
            State.Tick + TicksPerSecond);
        return ActionResult.Accept($"{ship.Name} withdrawing to {Catalog.Sector(yard).Name}. Order retained.");
    }

    public bool CanResumeDuty(Ship ship) => ship.Withdrawal is { Phase: WithdrawalPhase.AtYard } withdrawal &&
        IsRepairYard(withdrawal.Yard, ship.Banner) && ship.HitPoints >= .9f * ship.MaximumHull && IsRestoredOrderValid(ship);

    private ActionResult ResumeWithdrawal(ShipId id, bool standBy)
    {
        if (Find(id) is not { Alive: true, Banner: Banner.Freehold, Withdrawal: { Phase: WithdrawalPhase.AtYard } withdrawal } ship ||
            !IsRepairYard(withdrawal.Yard, ship.Banner) || ship.HitPoints < .9f * ship.MaximumHull)
            return ActionResult.Reject("Reach the yard and repair the hull before returning to duty.");
        if (!standBy && !IsRestoredOrderValid(ship))
            return ActionResult.Reject("The retained route is closed. Reassign at the yard after releasing the withdrawal.");
        if (standBy) ship.Order = Order.StandbyAt(ship.Sector);
        ship.Withdrawal = null;
        ship.Status = standBy ? "Standing by at the yard" : $"Returning to {ship.Order.Duty.ToString().ToLowerInvariant()} duty";
        return ActionResult.Accept($"{ship.Name} resumed {ship.Order.Duty.ToString().ToLowerInvariant()} duty.");
    }

    private bool IsRestoredOrderValid(Ship ship) => ship.Order.Duty switch
    {
        Duty.Haul => Accessible(ship.Banner, ship.Order.Source) && Accessible(ship.Banner, ship.Order.Destination),
        Duty.Mine => Accessible(ship.Banner, ship.Order.Destination),
        _ => true
    };

    private void ManageRivalWithdrawals(Banner banner)
    {
        var committed = State.Ships.Find(ship => ship.Alive && ship.Banner == banner && ship.Withdrawal is not null);
        if (committed is not null)
        {
            if (committed.Withdrawal?.Phase == WithdrawalPhase.AtYard)
            {
                if (committed.HitPoints < .9f * committed.MaximumHull) RepairVessel(committed);
                if (committed.HitPoints >= .9f * committed.MaximumHull)
                {
                    if (!IsRestoredOrderValid(committed)) committed.Order = Order.StandbyAt(committed.Sector);
                    committed.Withdrawal = null;
                }
            }
            else if (committed.Withdrawal?.Phase == WithdrawalPhase.YardLost && FindWithdrawalYard(committed) is { } alternate)
                BeginWithdrawal(banner, committed.Id, alternate);
            return;
        }
        foreach (var ship in State.Ships)
        {
            if (!ship.Alive || ship.Banner != banner || ship.TransitSeconds != 0 || !ship.Order.IsCombat() ||
                ship.HitPoints > .35f * ship.MaximumHull || FindWithdrawalYard(ship) is not { } yard ||
                !FindLane(ship.Sector, yard, banner, false, out _, out var hops) || hops > ship.Fuel) continue;
            if (BeginWithdrawal(banner, ship.Id, yard).Ok) return;
        }
    }

    private void RunWithdrawal(Ship ship, Withdrawal plan)
    {
        if (!IsRepairYard(plan.Yard, ship.Banner))
        {
            ship.Withdrawal = plan with { Phase = WithdrawalPhase.YardLost };
            Wait(ship, "Repair yard lost · select another yard");
            return;
        }
        if (ship.Sector == plan.Yard)
        {
            ship.Withdrawal = plan with { Phase = WithdrawalPhase.AtYard };
            if (ship.Banner == Banner.Freehold && State.AutoResumeWithdrawals)
            {
                if (ship.HitPoints < .9f * ship.MaximumHull) RepairVessel(ship);
                if (CanResumeDuty(ship))
                {
                    ship.Withdrawal = null;
                    ship.Status = $"Auto-resumed {ship.Order.Duty.ToString().ToLowerInvariant()} duty";
                    Report($"{ship.Name} auto-repaired and resumed {ship.Order.Duty.ToString().ToLowerInvariant()} duty.", NoticeKind.Info);
                    return;
                }
            }
            Wait(ship, ship.HitPoints < .9f * ship.MaximumHull ? "At repair yard · hull service needed" : "At repair yard · ready for duty");
            return;
        }
        var covered = HasWithdrawalCover(ship);
        if (!FindLane(ship.Sector, plan.Yard, ship.Banner, false, Span<SectorId>.Empty, out var hop, out _,
            coveredDeparture: covered))
        {
            ship.Withdrawal = plan with { Phase = WithdrawalPhase.WaitingForLane };
            Wait(ship, IsLoadedConvoy(ship) ? "Withdrawal waiting for a safe lane · assign a nearby escort or reroute" :
                "Withdrawal waiting for a safe lane");
            return;
        }
        if (ship.Fuel == 0)
        {
            ship.Withdrawal = plan with { Phase = WithdrawalPhase.WaitingForFuel };
            Wait(ship, "Withdrawal needs a fuel cell");
            return;
        }
        if (plan.Hop != hop || plan.Phase is not (WithdrawalPhase.Approach or WithdrawalPhase.Spooling))
        {
            ship.Withdrawal = plan with { Hop = hop, Phase = WithdrawalPhase.Approach, ReadyAt = State.Tick + TicksPerSecond,
                Extended = false };
            return;
        }
        if (plan.Phase == WithdrawalPhase.Approach)
        {
            var atGate = ship.Sector != Flagship.Sector || Vector2.DistanceSquared(ship.Position, Gate(ship.Sector, hop)) <=
                GateApproachRadius * GateApproachRadius;
            if (!atGate || State.Tick < plan.ReadyAt) { Wait(ship, "Withdrawal approaching the gate"); return; }
            ship.Withdrawal = plan with { Phase = WithdrawalPhase.Spooling, ReadyAt = State.Tick + SpoolDuration };
            Wait(ship, "Withdrawal spooling · 2s");
            return;
        }
        if (State.Tick < plan.ReadyAt)
        {
            Wait(ship, $"Withdrawal spooling · {(int)Math.Ceiling((plan.ReadyAt - State.Tick) / (double)TicksPerSecond)}s");
            return;
        }
        Move(ship, plan.Yard, coveredDeparture: covered);
        if (ship.TransitSeconds > 0) ship.Withdrawal = plan with { Phase = WithdrawalPhase.InLane };
    }
}

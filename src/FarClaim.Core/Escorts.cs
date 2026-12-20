using System.Numerics;

namespace FarClaim.Core;

public enum WardCondition { None, Ready, WardMissing, InTransit, OutOfRange, ShieldEmpty, Recovering }
public readonly record struct WardCoverage(ShipId? Ward, WardCondition Condition, int RecoverySeconds);

public sealed partial class Campaign
{
    private const float WardRange = 430;
    private const int InterceptCooldown = 8 * TicksPerSecond;

    private static bool CanEscort(Ship ship) => ship.Alive && ship.Withdrawal is null && ship.Crew >= ship.RequiredCrew &&
        ship.Hull is Hull.Escort or Hull.Frigate or Hull.Capital;

    private bool IsWard(Ship ship) => ship.Id == State.Flagship || ship.Hull is Hull.Hauler or Hull.Lighter || ship.Order.Duty == Duty.Haul ||
        ship.Freight is { Phase: FreightPhase.Loaded };

    private bool CanWard(Ship escort, Ship? ward) => ward is { Alive: true } && ward.Banner == escort.Banner &&
        escort.Id != ward.Id && IsWard(ward);

    public bool CanEscortWard(Ship escort, Ship ward) => CanEscort(escort) && CanWard(escort, ward);

    public WardCoverage AssessWard(Ship escort)
    {
        if (escort.Order.Ward is not { } id) return default;
        var ward = Find(id);
        if (ward is null || !CanWard(escort, ward)) return new(id, WardCondition.WardMissing, 0);
        if (escort.TransitSeconds > 0 || ward.TransitSeconds > 0) return new(id, WardCondition.InTransit, 0);
        if (!CanEscort(escort) || escort.Docked || ward.Docked || escort.Sector != ward.Sector ||
            escort.Sector == Flagship.Sector && Vector2.DistanceSquared(escort.Position, ward.Position) > WardRange * WardRange)
            return new(id, WardCondition.OutOfRange, 0);
        if (escort.Shield < 1) return new(id, WardCondition.ShieldEmpty, 0);
        var recovery = (int)Math.Ceiling(Math.Max(0, escort.WardReadyTick - State.Tick) / (double)TicksPerSecond);
        return new(id, recovery > 0 ? WardCondition.Recovering : WardCondition.Ready, recovery);
    }

    private void RunNamedEscort(Ship escort, ShipId id)
    {
        if (Find(id) is not { } ward || !CanWard(escort, ward))
        {
            escort.Order = Order.StandbyAt(escort.Sector);
            Wait(escort, "Ward lost · choose another ship");
            if (escort.Banner == Banner.Freehold) Report($"{escort.Name} lost its ward and is standing by.", NoticeKind.Alert);
            return;
        }
        var destination = ward.TransitSeconds > 0 ? ward.Next : ward.Sector;
        if (!Move(escort, destination, true)) return;
        escort.Voyage = Voyage.Working;
        escort.Status = AssessWard(escort).Condition == WardCondition.Ready ? $"Shielding {ward.Name}" : $"Following {ward.Name}";
    }

    private int ShareWardHit(Ship ward, int amount, Banner attacker, ShipId? source)
    {
        if (amount < 3) return 0;
        Ship? guard = null;
        foreach (var candidate in State.Ships)
        {
            if (candidate.Order.Ward != ward.Id || guard is not null && candidate.Id.Value >= guard.Id.Value ||
                AssessWard(candidate).Condition != WardCondition.Ready) continue;
            guard = candidate;
        }
        if (guard is null) return 0;
        var absorbed = Math.Min((int)guard.Shield, Math.Min(12, (int)(amount * .35f)));
        guard.WardReadyTick = State.Tick + InterceptCooldown;
        if (guard.Banner == Banner.Freehold)
        {
            CreditOfficerTask(guard, OfficerTask.Escort, $"ward:{ward.Id.Value}:{State.Tick}", absorbed,
                $"Protected {ward.Name} from {attacker}");
            if (CaptainOf(guard) is { } captain)
            {
                if (absorbed >= 3)
                    RecordCaptainQualification(captain, CaptainCertificate.Military, guard.Id, guard.Sector, absorbed,
                        $"ward:{guard.Id.Value}:{State.Tick}");
                ChangeOfficerLoyalty(captain, 1, "Protected ward", $"ward:{guard.Id.Value}:{State.Tick}");
            }
        }
        Damage(guard, absorbed, guard.Position, attacker, source, allowEscort: false);
        return absorbed;
    }
}

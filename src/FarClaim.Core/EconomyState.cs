using System.Text.Json.Serialization;

namespace FarClaim.Core;

// Economy fields added by the economic-friction overhaul. The owning model types
// (Ship, PortProcessing) are declared partial so this file can extend them without
// touching save-model definitions; System.Text.Json serializes these public members.
public sealed partial class Ship
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int WagesPaid { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int CrewPaySeconds { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool CrewUnpaid { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Order? UnpaidOrder { get; set; }
}

public sealed partial class PortProcessing
{
    public int UpkeepSeconds;
    public bool UpkeepThrottled;
    public bool UpkeepUnfunded;
    public float RelayStressDrain;
}

public sealed partial class Campaign
{
    public const int CrewWagePerCrew = 12;
    public const int LevelOneRelicQuota = 4;
    private const int CrewPayIntervalSeconds = 60;
    private const int UpkeepIntervalSeconds = 120;
    private const int UpkeepAlloyPerCycle = 1;
    private const int UpkeepSilicaPerCycle = 1;
    private const float UpkeepThrottleOutput = 0.6f;
    private const double WearOverhaulCreditsPerPoint = 0.5;

    public int CycleCrewPay(Ship ship)
    {
        var wage = ship.Banner == Banner.Freehold ? State.Governance?.Policy switch
        {
            OperatingPolicy.HazardPay => 15,
            OperatingPolicy.LeanMargins => 9,
            _ => CrewWagePerCrew
        } : CrewWagePerCrew;
        return Math.Max(0, ship.Crew) * wage;
    }

    public int LifetimeNet(Ship ship) => ship.LifetimeMargin - ship.WagesPaid;

    private bool ChargeDeliveryCrewPay(Ship ship)
    {
        if (ship.Banner != Banner.Freehold || ship.Id == State.Flagship ||
            ship.Order.Duty is not (Duty.Mine or Duty.Haul) || ship.TripWagesPaid) return true;
        return ChargeCrewPay(ship, "delivery");
    }

    private bool ChargeCrewPay(Ship ship, string reason)
    {
        var wage = CycleCrewPay(ship);
        if (wage <= 0) return true;
        var treasury = Of(ship.Banner);
        if (treasury.Credits < wage)
        {
            StandDownForUnpaidCrew(ship, wage, reason);
            return false;
        }
        treasury.Credits -= wage;
        RecordEconomy(EconomyEntryKind.CrewPay, ship.Sector, ship.Banner, EconomyAccount.Faction,
            EconomyAccount.Consumed, wage, ship: ship.Id);
        ship.WagesPaid += wage;
        ship.CrewUnpaid = false;
        return true;
    }

    private void StandDownForUnpaidCrew(Ship ship, int wage, string reason)
    {
        if (ship.Freight is { } freight) ReleaseFreight(ship, freight, FreightOutcome.Cancelled);
        ship.Shipment = null;
        ship.Assault = null;
        if (ship.Order.Duty != Duty.Standby) ship.UnpaidOrder ??= ship.Order;
        ship.Order = Order.StandbyAt(ship.Sector);
        ship.Voyage = Voyage.Idle;
        ship.CrewPaySeconds = 0;
        ship.WatchSeconds = 0;
        ship.OutboundWatch = false;
        ship.CrewUnpaid = true;
        ship.Status = "Crew unpaid · standing down at berth";
        if (ship.Banner == Banner.Freehold)
            Report($"{ship.Name} could not cover {wage:N0} cr crew wages for {reason} · standing down.", NoticeKind.Alert);
    }

    private void AccrueDutyCrewPay()
    {
        foreach (var ship in State.Ships)
        {
            if (ship.CrewUnpaid && ship.UnpaidOrder is { } pending && ship.Alive &&
                ship.Banner == Banner.Freehold && ship.Crew >= ship.RequiredCrew)
            {
                var wage = CycleCrewPay(ship);
                var treasury = Of(ship.Banner);
                if (treasury.Credits >= wage)
                {
                    treasury.Credits -= wage;
                    RecordEconomy(EconomyEntryKind.CrewPay, ship.Sector, ship.Banner, EconomyAccount.Faction,
                        EconomyAccount.Consumed, wage, ship: ship.Id);
                    ship.WagesPaid += wage;
                    ship.CrewUnpaid = false;
                    ship.UnpaidOrder = null;
                    ship.Order = ship.SuspendedOrder ?? pending;
                    ship.SuspendedOrder = null;
                    ship.Voyage = Voyage.Idle;
                    ship.Status = "Crew re-engaged · standing order resumes";
                    if (ship.Banner == Banner.Freehold)
                        Report($"{ship.Name} crew paid ({wage:N0} cr) · standing order resumes.", NoticeKind.Trade);
                }
                continue;
            }
            if (!EarnsDutyCrewPay(ship))
            {
                ship.CrewPaySeconds = 0;
                continue;
            }
            ship.CrewPaySeconds++;
            if (ship.CrewPaySeconds < CrewPayIntervalSeconds) continue;
            ship.CrewPaySeconds -= CrewPayIntervalSeconds;
            ChargeCrewPay(ship, "patrol duty");
        }
    }

    private bool EarnsDutyCrewPay(Ship ship) =>
        ship.Alive && ship.Banner == Banner.Freehold && ship.Id != State.Flagship &&
        ship.Crew > 0 && ship.Crew >= ship.RequiredCrew &&
        ship.Order.Duty is Duty.Patrol or Duty.Escort &&
        ship.Withdrawal is null && ship.Posting is null && ship.Freight is null && !ship.Docked &&
        ship.Voyage is Voyage.Working or Voyage.InLane or Voyage.Departing;

    public int StationUpkeepCost(Port port)
    {
        var facilities = Catalog.CountFacilities(port.Facilities);
        var cost = 0;
        foreach (var facility in new[] { Facility.Refinery, Facility.Shipyard })
            if (RequiresFacilityUpkeep(port, port.Level, facility))
                cost += Catalog.Station(facility).CycleUpkeep(facilities);
        return cost;
    }

    private void OperateFacilityUpkeep(SectorId at, Port port, PortProcessing state, int level, int dt)
    {
        if (!RequiresFacilityUpkeep(port, level, Facility.Refinery) &&
            !RequiresFacilityUpkeep(port, level, Facility.Shipyard))
        {
            state.UpkeepSeconds = 0;
            state.UpkeepThrottled = false;
            state.UpkeepUnfunded = false;
            return;
        }

        state.UpkeepSeconds += dt;
        while (state.UpkeepSeconds >= UpkeepIntervalSeconds)
        {
            state.UpkeepSeconds -= UpkeepIntervalSeconds;
            var cost = StationUpkeepCost(port);
            state.UpkeepUnfunded = FreeFunds(at) < cost;
            if (!state.UpkeepUnfunded && DepotSpendable(port, Material.Alloy, PortSupplyPriority.Industry) >= UpkeepAlloyPerCycle &&
                DepotSpendable(port, Material.Silica, PortSupplyPriority.Industry) >= UpkeepSilicaPerCycle)
            {
                port.Stock = port.Stock.Add(Material.Alloy, -UpkeepAlloyPerCycle)
                    .Add(Material.Silica, -UpkeepSilicaPerCycle);
                RecordDepotUse(port, new(Alloy: UpkeepAlloyPerCycle, Silica: UpkeepSilicaPerCycle));
                port.Funds -= cost;
                RecordEconomy(EconomyEntryKind.StationUpkeep, at, port.Owner, EconomyAccount.Exchange,
                    EconomyAccount.Consumed, cost);
                RecordEconomy(EconomyEntryKind.StationUpkeep, at, port.Owner, EconomyAccount.Depot,
                    EconomyAccount.Consumed, material: Material.Alloy, units: UpkeepAlloyPerCycle);
                RecordEconomy(EconomyEntryKind.StationUpkeep, at, port.Owner, EconomyAccount.Depot,
                    EconomyAccount.Consumed, material: Material.Silica, units: UpkeepSilicaPerCycle);
                state.UpkeepThrottled = false;
            }
            else
            {
                state.UpkeepThrottled = true;
            }
        }
    }

    private static bool RequiresFacilityUpkeep(Port port, int level, Facility facility) =>
        level >= 2 && port.Has(facility) &&
        Catalog.Station(facility).CycleUpkeep(Catalog.CountFacilities(port.Facilities)) > 0;

    private static float UpkeepOutputFactor(Port port, PortProcessing state, Facility facility) =>
        state.UpkeepThrottled && RequiresFacilityUpkeep(port, Math.Max(1, port.Level), facility) ? UpkeepThrottleOutput : 1f;

    private static int ModuleOverhaulCost(Ship ship)
    {
        if (ship.ModuleWear is not { Length: > 0 } wear) return 0;
        double total = 0;
        foreach (var value in wear)
            if (float.IsFinite(value) && value > 0)
                total += value;
        if (total <= 0) return 0;
        return (int)Math.Min(int.MaxValue, Math.Ceiling(total * WearOverhaulCreditsPerPoint));
    }
}

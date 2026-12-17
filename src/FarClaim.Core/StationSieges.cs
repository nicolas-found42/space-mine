using System.Numerics;

namespace FarClaim.Core;

public enum BatteryPolicy { FireWhenReady, HoldForAssaults }
public sealed record AssaultCommitment(SectorId Target, Banner Owner, long DueAt, bool Interrupted = false);
public readonly record struct SiegeReadiness(int Threats, int? NextStrikeSeconds, int Interrupted, int ReinforcedSeconds);
public readonly record struct BatteryReadiness(BatteryPolicy Policy, int Cells, int Threats, int? NextStrikeSeconds, int Interrupted,
    SupplyForecast Supply, string? DeliveryBlocker = null)
{
    public int PossibleShots => Cells / Campaign.BatteryCellsPerShot;
}

public sealed partial class Campaign
{
    public const int BatteryCellsPerShot = 1;
    private const int AssaultWindup = 2 * TicksPerSecond;
    private readonly List<Ship> siegeShips = new(32);

    public BatteryReadiness AssessBattery(SectorId at)
    {
        if (!Valid(at) || At(at).Port is not { } port || !port.Has(Facility.Battery)) return default;
        var siege = AssessSiege(at);
        var supply = ForecastSupply(at, Material.Cells, StockPool.Depot);
        return new(port.BatteryPolicy, DepotSpendable(port, Material.Cells, PortSupplyPriority.Military), siege.Threats,
            siege.NextStrikeSeconds, siege.Interrupted, supply, BatteryDeliveryBlocker(at, supply));
    }

    private string? BatteryDeliveryBlocker(SectorId at, SupplyForecast supply)
    {
        if (supply.ArrivalSeconds is not null) return null;
        if (supply.Inbound <= 0) return "No Cells delivery booked";
        foreach (var ship in State.Ships)
        {
            if (!ship.Alive) continue;
            var order = ship.Shipment;
            var contract = ship.Freight;
            if (!(order is { Sale: false, Material: Material.Cells, Destination: var orderedAt } && orderedAt == at) &&
                !(contract is { Terms: { Material: Material.Cells, Destination: var contractedAt } } && contractedAt == at)) continue;
            if (ship.Id == State.Flagship) return "Manual Cells delivery pending";
            var from = ship.TransitSeconds > 0 ? ship.Next : ship.Sector;
            if (!FindLane(from, at, ship.Banner, false, out _, out var hops)) return "Cells convoy needs a safe lane";
            if (hops > ship.Fuel) return "Cells convoy needs fuel";
        }
        return "Booked Cells delivery is delayed";
    }

    public SiegeReadiness AssessSiege(SectorId at)
    {
        if (!Valid(at) || At(at).Port is not { } port) return default;
        var local = at == Flagship.Sector;
        var threats = 0;
        var interrupted = 0;
        long? next = null;
        foreach (var ship in State.Ships)
        {
            if (!CanSiege(ship, at, port.Owner) || !InSiegeRange(ship, local)) continue;
            threats++;
            if (ship.Assault is not { } strike || strike.Target != at || strike.Owner != port.Owner) continue;
            if (strike.Interrupted) interrupted++;
            else if (next is null || strike.DueAt < next) next = strike.DueAt;
        }
        var seconds = next is { } due ? (int?)Math.Ceiling(Math.Max(0, due - State.Tick) / (double)TicksPerSecond) : null;
        return new(threats, seconds, interrupted, port.ReinforcedSeconds);
    }

    private ActionResult PrepareBattery(SectorId at, BatteryPolicy policy)
    {
        if (!Valid(at) || !Enum.IsDefined(policy) || At(at).Port is not { Owner: Banner.Freehold } port ||
            !port.Has(Facility.Battery)) return ActionResult.Reject("Select a Freehold port with an installed battery.");
        port.BatteryPolicy = policy;
        return ActionResult.Accept(policy == BatteryPolicy.HoldForAssaults ? "Battery holds fire until a strike is due." :
            "Battery fires on assaulters in range when ready.");
    }

    public Banner? AssaultAwaitingWar(Ship ship) =>
        IsStagedForSiege(ship, ship.Sector) && At(ship.Sector).Port is { } port && port.Owner != ship.Banner &&
        !Hostile(ship.Banner, port.Owner) ? port.Owner : null;

    private bool CanSiege(Ship ship, SectorId at, Banner owner) =>
        IsStagedForSiege(ship, at) && Hostile(ship.Banner, owner);

    private static bool IsStagedForSiege(Ship ship, SectorId at) => ship.Alive && !ship.Docked && ship.Withdrawal is null && ship.Sector == at &&
        ship.TransitSeconds == 0 && ship.Crew >= ship.RequiredCrew && ship.Order is { Duty: Duty.Assault } order && order.Source == at;

    private static bool InSiegeRange(Ship ship, bool local) => !local ||
        ship.Position.LengthSquared() <= TacticalRuntime.PortSiegeRange * TacticalRuntime.PortSiegeRange;

    private bool ResolveStationSiege(Sector sector, Port port, List<Ship> ships, bool local, long clock)
    {
        siegeShips.Clear();
        var hostile = false;
        foreach (var ship in ships)
        {
            var assaulting = CanSiege(ship, sector.Id, port.Owner);
            if (!assaulting || !InSiegeRange(ship, local))
            {
                ship.Assault = null;
                hostile |= assaulting;
                continue;
            }
            hostile = true;
            if (ship.Assault is not { } strike || strike.Target != sector.Id || strike.Owner != port.Owner ||
                strike.Interrupted && strike.DueAt <= State.Tick)
                ship.Assault = new(sector.Id, port.Owner, State.Tick + AssaultWindup);
            siegeShips.Add(ship);
        }
        if (siegeShips.Count == 0) return hostile;
        if (port.ReinforcedSeconds > 0) return hostile;
        siegeShips.Sort(static (a, b) => a.Id.Value.CompareTo(b.Id.Value));
        var portRatio = Math.Clamp((float)port.Integrity / port.MaximumIntegrity, 0f, 1f);
        var batteryFired = FireBattery(sector.Id, port, local, clock, portRatio);
        var defenders = tacticalRuntime.GetBannerScreen(port.Owner);
        var mitigation = defenders / (defenders + TacticalRuntime.PortScreenHalfWeight);
        var warrant = ClaimWarrantDamageFactor(sector.Id, port.Owner);
        foreach (var attacker in siegeShips)
        {
            if (!attacker.Alive || attacker.Assault is not { Interrupted: false } due || due.DueAt > State.Tick) continue;
            var weapon = attacker.Fit.Gun switch { Module.ArcLance => 1.20f, Module.Scattergun => 0.80f, _ => 1f };
            var baseDamage = Firepower(attacker) * .50f * weapon * CompanySiegeMultiplier(attacker) *
                (.6f + .4f * TacticalRuntime.HullRatio(attacker));
            if (attacker.Banner == Banner.Freehold) baseDamage *= warrant;
            var burstMitigation = batteryFired ? .54f : 1f;
            var damage = Math.Max(2, (int)MathF.Round(baseDamage * burstMitigation * (1f - .72f * mitigation)));
            attacker.Assault = due with { DueAt = State.Tick + AssaultWindup };
            port.Integrity -= damage;
            var triggerFloor = Math.Max(1, port.MaximumIntegrity / 4);
            if (port.ReinforcementArmed && port.Integrity <= triggerFloor)
            {
                port.Integrity = triggerFloor;
                port.ReinforcementArmed = false;
                port.ReinforcedSeconds = DefaultReinforcementSeconds;
                if (port.Owner == Banner.Freehold)
                    Report($"{Catalog.Sector(sector.Id).Name} entered {DefaultReinforcementSeconds}s siege reinforcement!", NoticeKind.Alert);
                break;
            }
            if (port.Integrity <= 0)
            {
                foreach (var ship in siegeShips) ship.Assault = null;
                Capture(sector, port, attacker.Banner);
                break;
            }
        }
        return hostile;
    }

    private bool FireBattery(SectorId at, Port port, bool local, long clock, float integrity)
    {
        if (!port.Has(Facility.Battery) || DepotSpendable(port, Material.Cells, PortSupplyPriority.Military) < BatteryCellsPerShot) return false;
        var cadence = integrity > .5f && siegeShips.Count >= 2 ? 2 : 3;
        var holding = port.BatteryPolicy == BatteryPolicy.HoldForAssaults;
        if (!holding && clock % cadence != 0) return false;
        Ship? target = null;
        var threat = float.NegativeInfinity;
        foreach (var ship in siegeShips)
        {
            if (holding && (ship.Assault is not { Interrupted: false } strike || strike.DueAt > State.Tick)) continue;
            var danger = Firepower(ship) * (.6f + .4f * TacticalRuntime.HullRatio(ship));
            if (danger <= threat) continue;
            threat = danger;
            target = ship;
        }
        if (target is null) return false;

        port.Stock = port.Stock.Add(Material.Cells, -BatteryCellsPerShot);
        RecordStockFlow(port, Material.Cells, StockPool.Depot, -BatteryCellsPerShot);
        RecordEconomy(EconomyEntryKind.Combat, at, port.Owner, EconomyAccount.Depot, EconomyAccount.Consumed,
            material: Material.Cells, units: BatteryCellsPerShot);
        if (local)
        {
            var direction = TacticalRuntime.NormalizeOrZero(target.Position);
            var muzzle = direction * BerthRadius;
            Emit(NoticeKind.Shot, muzzle, muzzle + direction * 44, port.Owner);
        }
        tacticalRuntime.StruckShips.Add(target.Id.Value);
        Damage(target, Math.Max(10, (int)MathF.Round(13 + 13 * integrity)), target.Position, port.Owner);
        return true;
    }
}

using System.Numerics;

namespace FarClaim.Core;

public enum Baffle { Standard, Fines, Bulk }
public enum Partition { Open, Quarter, Half, Exclusive }
public enum LaunchBay { Empty, Pod, Collector }
public enum TankReserve { Standard, Lean, Deep }
public enum SearchPlan { Standard, Local, Veteran }

public readonly record struct CargoSystems(Baffle Gate, Partition Reserve, Material Priority,
    LaunchBay Bay, TankReserve Fuel, SearchPlan Search)
{
    public bool Valid() => Enum.IsDefined(Gate) && Enum.IsDefined(Reserve) && Enum.IsDefined(Priority) &&
        Enum.IsDefined(Bay) && Enum.IsDefined(Fuel) && Enum.IsDefined(Search);

    public int Draw() => Bay switch { LaunchBay.Collector => 6, LaunchBay.Pod => 3, _ => 0 };
    public int Mass() => Bay switch { LaunchBay.Collector => 9, LaunchBay.Pod => 12, _ => 0 };
    public int Price() => Bay switch { LaunchBay.Collector => 295, LaunchBay.Pod => 210, _ => 0 };
    public int FuelFloor() => Fuel switch { TankReserve.Lean => 1, TankReserve.Deep => 8, _ => 4 };
    public int SearchHops(int deliveries) => Search switch { SearchPlan.Local => 1, SearchPlan.Veteran when deliveries >= 3 => 4, _ => 2 };
    public int Protected(int capacity) => Reserve switch
    {
        Partition.Quarter => capacity / 4, Partition.Half => capacity / 2, Partition.Exclusive => capacity, _ => 0
    };

    // Only loose pickups use the divider. Contract loading and station transfers have their own reservations.
    public int Intake(Ship ship, Material material)
    {
        var reserved = material == Priority ? 0 : Math.Max(0, Protected(ship.Capacity) - ship.Cargo[Priority]);
        return Math.Max(0, ship.Capacity - ship.Cargo.Total - reserved);
    }

    public int CaptureRadius(int units, float relativeSpeedSquared) => Gate switch
    {
        Baffle.Fines => units <= 2 && relativeSpeedSquared <= 90 * 90 ? 48 : 14,
        Baffle.Bulk => units > 2 || relativeSpeedSquared > 90 * 90 ? 40 : 16,
        _ => 26
    };
}

public sealed record LaunchCutter : Command;
public sealed record LaunchTender : Command;
public sealed record TenderTrip(ShipId Carrier, SectorId Sector, LaunchBay Bay, Material Material, int Units,
    Vector2 Start, long Departed, int Duration, RockId? Target = null);

public sealed partial class Campaign
{
    private ActionResult DispatchTender(bool cut = false)
    {
        var ship = Flagship;
        var gear = ship.Fit.CargoGear;
        if (cut && ship.ToolsStowed) return ActionResult.Reject("Deploy the tools before launching a cutter.");
        if (cut && gear.Bay != LaunchBay.Collector) return ActionResult.Reject("Fit a collector in Parts / Cargo to mine remotely.");
        if (gear.Bay == LaunchBay.Empty) return ActionResult.Reject("Fit a pod or collector under Parts / Cargo.");
        if (State.Tender != null) return ActionResult.Reject("A tender is already in flight.");
        if (ship.Docked || !ship.Alive) return ActionResult.Reject("Launch in open space.");
        var pod = gear.Bay == LaunchBay.Pod;
        var cost = pod || gear.Fuel != TankReserve.Lean ? 2 : 1;
        if (ship.Fuel - cost < gear.FuelFloor()) return ActionResult.Reject($"Keep {gear.FuelFloor()} fuel in reserve. Launch needs {cost}.");
        var start = ship.Position;
        var material = gear.Priority;
        RockId? target = null;
        int units;
        if (pod)
        {
            if (Local.Port?.Owner != Banner.Freehold) return ActionResult.Reject("A pod needs a local Freehold depot.");
            if (ship.Shipment != null) return ActionResult.Reject("Settle the active shipment first.");
            var witnessed = material == Material.Cells && State.Progress.CorridorProof is { } proof && proof.Carrier == ship.Id
                ? proof.InHold : 0;
            units = Math.Min(12, Math.Max(0, UncommittedCargo(ship, material) - witnessed));
            if (units == 0) return ActionResult.Reject($"No loose {MaterialName(material)} aboard. Check Cargo priority.");
            if (AvailableCapacity(ship.Sector, false) < units) return ActionResult.Reject("Depot lacks space for the pod.");
            ship.Cargo = ship.Cargo.Add(material, -units);
        }
        else
        {
            var range = cost == 1 ? 330 : 620;
            if (cut)
            {
                var rock = Local.Rocks.Find(r => r.Priority && r.Scanned) ?? AimedRock();
                if (rock is not { Scanned: true }) return ActionResult.Reject("Aim at a surveyed face or mark a seam in Mining (V).");
                if (Vector2.DistanceSquared(rock.Position, ship.Position) > range * range)
                    return ActionResult.Reject($"Approach seam #{rock.Id.Value} to within {range} u.");
                if (gear.Intake(ship, rock.Material) == 0) return ActionResult.Reject("Check hold space and intake partition.");
                target = rock.Id;
                material = rock.Material;
                start = rock.Position;
                units = Math.Min(rock.Units, cost * 2);
            }
            else
            {
                var sample = Local.Flotsam.Where(f => !f.Towed && f.Units > 0 && gear.Intake(ship, f.Material) > 0 &&
                    Vector2.DistanceSquared(ship.Position, f.Position) <= range * range)
                    .OrderByDescending(f => f.Material == gear.Priority).ThenByDescending(f => f.Units).FirstOrDefault();
                if (sample == null) return ActionResult.Reject($"No eligible debris within {range} u. Check intake and space.");
                material = sample.Material;
                start = sample.Position;
                units = Math.Min(Math.Min(sample.Units, gear.Intake(ship, material)), cost * 4);
                sample.Units -= units;
                if (sample.Units > 0) sample.Body = null;
                if (sample.Units == 0)
                {
                    Local.Flotsam.Remove(sample);
                    flotsamGridDirty = true;
                }
            }
        }
        ship.Fuel -= cost;
        var distance = Vector2.Distance(start, pod ? Vector2.Zero : ship.Position);
        var seconds = 1 + (int)MathF.Ceiling(distance / 180);
        State.Tender = new(ship.Id, ship.Sector, gear.Bay, material, units, start, State.Tick, seconds * TicksPerSecond, target);
        if (target is { } seam) return ActionResult.Accept($"Cutter to #{seam.Value} · up to {units} t · {seconds * 2} s round trip · {cost} fuel");
        return ActionResult.Accept($"{gear.Bay} · {units} t {MaterialName(material)} · {seconds} s · {cost} fuel");
    }

    private void StepTender()
    {
        if (State.Tender is not { } trip || State.Tick - trip.Departed < trip.Duration) return;
        State.Tender = null;
        var sector = At(trip.Sector);
        var ship = Find(trip.Carrier);
        if (trip.Target is { } target)
        {
            Rock? rock = null;
            foreach (var candidate in sector.Rocks)
            {
                if (candidate.Id != target || candidate.Material != trip.Material || !candidate.Scanned) continue;
                rock = candidate;
                break;
            }
            if (rock == null || ship is not { Alive: true } || ship.Sector != trip.Sector || ship.Fit.CargoGear.Bay != LaunchBay.Collector)
            {
                Report("Collector lost contact before cutting. No ore lifted.", NoticeKind.Alert);
                return;
            }
            var amount = Math.Min(trip.Units, rock.Units);
            Extract(sector, rock, amount, ship.Position);
            State.Tender = trip with { Target = null, Units = amount, Departed = State.Tick };
            State.Progress.DroneMined += amount;
            Report($"Collector inbound · {amount} t {MaterialName(trip.Material)}.", NoticeKind.Collect);
            return;
        }
        var landed = 0;
        var drop = trip.Start;
        if (trip.Bay == LaunchBay.Pod)
        {
            drop = default;
            if (sector.Port is { Owner: Banner.Freehold } port && AvailableCapacity(trip.Sector, false) >= trip.Units)
            {
                landed = trip.Units;
                port.Stock = port.Stock.Add(trip.Material, landed);
                RecordStockFlow(port, trip.Material, StockPool.Depot, landed);
                if (ship != null) ship.TonsDelivered += landed;
                State.Progress.Delivered += landed;
            }
        }
        else if (ship is { Alive: true } && ship.Sector == trip.Sector)
        {
            drop = ship.Position;
            landed = Math.Min(trip.Units, ship.Fit.CargoGear.Intake(ship, trip.Material));
            ship.Cargo = ship.Cargo.Add(trip.Material, landed);
            State.Progress.Collected += landed;
        }
        AddDebris(sector, drop, default, trip.Material, trip.Units - landed);
        Report($"{trip.Bay} · {MaterialName(trip.Material)} · {landed} t received · {trip.Units - landed} t left in space", NoticeKind.Collect);
    }
}

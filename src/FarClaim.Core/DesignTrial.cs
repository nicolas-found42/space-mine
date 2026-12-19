namespace FarClaim.Core;

public enum TrialCut { Bulk, Trace, Pulse, Strip }

public readonly record struct TrialConditions(int Distance, TrialCut Cut, bool Burst, bool Loaded,
    Material Feed = Material.Ore, int Grade = 2, bool Launch = false)
{
    public TrialConditions(int Distance, bool Trace, bool Burst, bool Loaded, Material Feed = Material.Ore,
        int Grade = 2, bool Launch = false)
        : this(Distance, Trace ? TrialCut.Trace : TrialCut.Bulk, Burst, Loaded, Feed, Grade, Launch) { }
}
public readonly record struct TrialResult(int Mined, int Collected, int Trace, float PeakHeat, float Wear,
    float Speed, float StopDistance, float Shield, int Delivered, int FuelUsed, int Loose, int Residue = 0,
    int TestRounds = 0, float VolleyHeat = 0, float Clearance = 0, float Reach = 0);

public sealed partial class Campaign
{
    // Only the flight loop runs. No economy, AI, collisions with traffic or elapsed campaign time.
    public static TrialResult Trial(Hull hull, Fitting fit, TrialConditions conditions)
    {
        if (DesignBlocker(hull, fit) is { } issue) throw new ArgumentException(issue, nameof(fit));
        if (conditions.Distance is < 50 or > 500) throw new ArgumentOutOfRangeException(nameof(conditions));
        if (!Enum.IsDefined(conditions.Cut) || conditions.Grade is < 1 or > 4 || conditions.Feed is not (Material.Ore or Material.Silica or Material.Ice))
            throw new ArgumentOutOfRangeException(nameof(conditions));
        var sim = Legacy();
        var ship = sim.Flagship;
        var belt = sim.Local;
        ship.Hull = hull;
        ship.Fit = fit;
        ship.HitPoints = ship.MaximumHull;
        ship.Shield = ship.MaximumShield;
        ship.Heading = 0;
        ship.Position = ship.Velocity = default;
        ship.Docked = false;
        ship.Heat = 0;
        belt.Rocks.Clear();
        belt.Flotsam.Clear();
        belt.Rocks.Add(new Rock { Id = new(1), Position = new(conditions.Distance, 0), Radius = 18,
            Units = 500, Grade = conditions.Grade, Material = conditions.Feed, Scanned = true, TraceRemaining = conditions.Cut == TrialCut.Pulse ? 4 : 100 });
        if (conditions.Burst) sim.ToggleModuleOverheat(new(ship.Id, Slot.Beam));
        void Advance(FlightInput input)
        {
            sim.State.Tick++;
            sim.Fly(ship, input);
            sim.StepShipOverheat(ship, StepTime);
            sim.UpdateDebris(belt, ship);
            sim.StepTender();
            sim.ClearSignals();
        }
        var cutting = conditions.Cut switch
        {
            TrialCut.Trace => new FlightInput { Assay = true },
            TrialCut.Pulse => new FlightInput { Pulse = true, Brake = true },
            TrialCut.Strip => new FlightInput { Strip = true },
            _ => new FlightInput { Mine = true }
        };
        var heat = 0f;
        var fuel = ship.Fuel;
        for (var tick = 0; tick < 6 * TicksPerSecond; tick++)
        {
            if (conditions.Launch && tick == 2 * TicksPerSecond) sim.DispatchTender();
            // A through-cut leaves empty space. Follow the nearest remaining face
            // on the test stand rather than measuring several seconds of empty beam.
            var aimed = conditions.Cut == TrialCut.Bulk && fit.Beam == Module.ForkCutter
                ? sim.AimedRock() : sim.CutterContact()?.Rock;
            if (aimed == null && belt.Rocks.FirstOrDefault() is { Body: { } body } remnant)
            {
                var id = RockBody.Cells(body.Rows).MinBy(i =>
                    (remnant.Position + body.Offset(RockBody.Cell(i))).LengthSquared());
                ship.Heading = Angle(remnant.Position + body.Offset(RockBody.Cell(id)));
            }
            Advance(cutting);
            heat = Math.Max(heat, ship.Heat);
        }
        var loose = belt.Flotsam.Sum(item => item.Units);
        var mined = sim.State.Progress.HandMined;
        var collected = ship.Cargo.Total;
        var trace = sim.State.Progress.Assayed;
        var wear = GetModuleWear(ship, Slot.Beam);

        belt.Rocks.Clear();
        belt.Flotsam.Clear();
        ship.OverheatMask = 0;
        ship.Heat = 0;
        ship.Cargo = conditions.Loaded ? new(Ore: ship.Capacity) : default;
        for (var tick = 0; tick < 2 * TicksPerSecond; tick++)
            Advance(new(0, 1, false, false, false, false));
        var speed = ship.Velocity.Length();
        var start = ship.Position.X;
        for (var tick = 0; tick < 2 * TicksPerSecond && ship.Velocity.Length() > speed * .1f; tick++)
            Advance(new(0, 0, true, false, false, false));
        var stopping = ship.Position.X - start;
        ship.Shield = ship.Heat = 0;
        ship.Velocity = default;
        for (var tick = 0; tick < 2 * TicksPerSecond; tick++) Advance(default);
        var shield = ship.Shield;
        ship.Heat = 0;
        sim.Fire(ship);
        return new(mined, collected, trace, heat, wear, speed, stopping, shield, ship.TonsDelivered, fuel - ship.Fuel,
            loose, sim.State.Progress.Residue, sim.State.Shots.Count, ship.Heat,
            PilotClearance(ship), PilotReach(ship));
    }
}

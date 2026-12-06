using System.Numerics;

namespace FarClaim.Core;

public readonly record struct FlightPerformance(float LoadedMass, float ColdAcceleration, float TurnRate, float MaximumSpeed,
    float BrakeRetention, float ThrustHeatPerSecond)
{
    public float BrakeSeconds => Campaign.StepTime * MathF.Log(.1f) / MathF.Log(BrakeRetention);

    public static float ThrustOutput(float heat)
    {
        var rise = Math.Clamp((heat - 82) / 18, 0, 1);
        return 1 - .38f * rise * rise * (3 - 2 * rise);
    }
}

public sealed partial class Campaign
{
    public const int MaximumDockSpeed = 105;
    private const int FlightCooling = 15;
    private const float EmptyRigBrakeRetention = .943f;
    private static readonly float BrakeReferenceMass = Catalog.Mass(Hull.Rig, Catalog.Standard);

    public static FlightPerformance DescribeFlight(Hull hull, Fitting fitting, int cargoTons)
    {
        var mass = Catalog.Mass(hull, fitting) + Math.Max(0, cargoTons) / 2f;
        var drive = Catalog.Part(fitting.Drive);
        var turn = Math.Clamp(4.8f - mass / 115, 1.6f, 4.1f);
        // Flight control supplies a minimum brake authority even at capital-ship mass.
        var massRatio = Math.Min(1, BrakeReferenceMass / mass);
        var brakeScale = .70f + .30f * massRatio * massRatio;
        var retention = 1 - (1 - EmptyRigBrakeRetention) * brakeScale;
        return new(mass, drive.Rating * 128 / mass, turn, 330 + drive.Rating * .85f - mass * .25f,
            retention, drive.Heat - CoolingRate(fitting, FlightCooling));
    }

    private void Fly(Ship ship, FlightInput input)
    {
        if (ship.FireCooldown > 0) ship.FireCooldown--;
        if (ship.ScanCooldown > 0) ship.ScanCooldown--;
        if (ship.JumpCooldown > 0) ship.JumpCooldown--;
        Cool(ship, ship.Docked ? 38 : FlightCooling);
        if (ship.Docked) return;
        var headingError = input.Aim is { } aim && Vector2.DistanceSquared(aim, ship.Position) > 64 ?
            Wrap(Angle(aim - ship.Position) - ship.Heading) : 0;
        var turn = input.Turn != 0 ? input.Turn : Math.Clamp(headingError * 2.1f, -1, 1);
        var performance = DescribeFlight(ship.Hull, ship.Fit, ship.Cargo.Total);
        ship.TurnSpeed = Approach(ship.TurnSpeed, turn * performance.TurnRate, StepTime * 12f);
        ship.Heading = Wrap(ship.Heading + ship.TurnSpeed * StepTime);
        if (input.Thrust > 0)
        {
            var thrust = Catalog.Part(ship.Fit.Drive);
            var acceleration = performance.ColdAcceleration * FlightPerformance.ThrustOutput(ship.Heat);
            ship.Velocity += Unit(ship.Heading) * (acceleration * Math.Min(input.Thrust, 1) * StepTime);
            ship.Heat = Math.Min(100, ship.Heat + thrust.Heat * StepTime);
        }
        ship.Velocity *= input.Brake ? performance.BrakeRetention : .9985f;
        var maximumSpeed = performance.MaximumSpeed;
        if (ship.Velocity.LengthSquared() > maximumSpeed * maximumSpeed)
            ship.Velocity = Vector2.Normalize(ship.Velocity) * maximumSpeed;
        ship.Position += ship.Velocity * StepTime;
        Constrain(ship);
        var sector = At(ship.Sector);
        CollideRock(ship, sector);
        if (input.Scan && ship.ScanCooldown == 0) Scan(ship, sector);
        if ((input.Mine || input.Assay) && ship.Heat < 94) Mine(ship, sector, input.Assay);
        if (input.Fire && ship.FireCooldown == 0 && ship.Heat < 92) Fire(ship);
    }

    private static float Approach(float from, float to, float rate) => from + Math.Clamp(to - from, -rate, rate);

    private static int CoolingRate(Fitting fitting, int cooling) => cooling - Catalog.Part(fitting.Core).Heat;

    private static void Cool(Ship ship, int cooling)
    {
        ship.Heat = Math.Max(0, ship.Heat - CoolingRate(ship.Fit, cooling) * StepTime);
        if (ship.ShieldDelay > 0) ship.ShieldDelay--;
        else ship.Shield = Math.Min(ship.MaximumShield, ship.Shield + StepTime * (ship.Docked ? 16 : 5.6f));
    }

    private static void Constrain(Ship ship)
    {
        if (ship.Position.LengthSquared() <= Radius * Radius) return;
        var normal = Vector2.Normalize(ship.Position);
        ship.Position = normal * Radius;
        ship.Velocity -= normal * (1.25f * Math.Max(0, Vector2.Dot(normal, ship.Velocity)));
    }

    private void CollideRock(Ship ship, Sector sector)
    {
        foreach (var rock in sector.Rocks)
        {
            var offset = ship.Position - rock.Position;
            var minimum = rock.Radius + 12;
            var squared = offset.LengthSquared();
            if (squared >= minimum * minimum) continue;
            var normal = squared > 0.1f ? Vector2.Normalize(offset) : Unit(ship.Heading + MathF.PI);
            var speed = -Vector2.Dot(normal, ship.Velocity);
            ship.Position = rock.Position + normal * minimum;
            if (speed > 0) ship.Velocity += normal * speed * 1.36f;
            if (speed > 66) Damage(ship, (int)(speed / 19f), ship.Position, ship.Banner);
        }
    }

    private void Scan(Ship ship, Sector sector)
    {
        ship.ScanCooldown = 80;
        var max = Catalog.Part(ship.Fit.Scanner).Rating;
        var count = 0;
        foreach (var rock in sector.Rocks)
        {
            if (rock.Scanned || Vector2.DistanceSquared(rock.Position, ship.Position) > max * max) continue;
            rock.Scanned = true;
            count++;
        }
        State.Progress.Surveyed += count;
        if (count != 0) State.Progress.SurveyMask |= 1 << sector.Id.Value;
        Emit(NoticeKind.Scan, ship.Position, new(max, 0), ship.Banner);
        Report(count > 0 ? $"Survey returned {count} new seams." : "Survey clear. Approach an uncharted belt.", NoticeKind.Scan);
    }

    private void Mine(Ship ship, Sector sector, bool assay)
    {
        var beam = Catalog.Part(ship.Fit.Beam);
        var forward = Unit(ship.Heading);
        var origin = ship.Position + forward * 13;
        var reach = CutterReach(ship.Fit.Beam);
        var rock = TargetRock(sector, origin, forward, reach);
        if (rock is null)
        {
            if (State.Tick % 4 == 0) Emit(NoticeKind.Beam, origin, origin + forward * reach, ship.Banner);
            ship.Heat = Math.Min(100, ship.Heat + beam.Heat * StepTime * 0.55f);
            return;
        }
        if (State.Tick % 3 == 0) Emit(NoticeKind.Beam, origin, rock.Position, ship.Banner, rock.Material);
        var precision = assay && rock.Scanned && rock.TraceRemaining > 0;
        ship.Heat = Math.Min(100, ship.Heat + beam.Heat * StepTime * (precision ? 1.31f : 1));
        rock.Fracture += beam.Rating * StepTime * (precision ? 0.79f : rock.Scanned ? 1.22f : 0.83f);
        var hardness = 4 + rock.Grade * 2;
        if (rock.Fracture < hardness) return;
        rock.Fracture -= hardness;
        var tons = Math.Min(rock.Units, precision ? 3 : rock.Scanned ? 4 : 2);
        rock.Units -= tons;
        State.Progress.HandMined += tons;
        var direction = Vector2.Normalize(ship.Position - rock.Position);
        var originOfDebris = rock.Position + direction * rock.Radius * 0.8f;
        var debrisVelocity = direction * 40 + Unit(Range(6284) / 1000f) * 12;
        var harvested = precision ? Catalog.Sector(sector.Id).Trace : rock.Material;
        AddDebris(sector, originOfDebris, debrisVelocity, harvested, precision ? 1 : tons);
        if (precision)
        {
            rock.TraceRemaining--;
            State.Progress.Assayed++;
            if (tons > 1) AddDebris(sector, originOfDebris, debrisVelocity * 0.85f, rock.Material, tons - 1);
        }
        Emit(NoticeKind.Break, rock.Position, ship.Position, ship.Banner, harvested);
        if (rock.Units == 0) sector.Rocks.Remove(rock);
    }

    public Rock? AimedRock()
    {
        var ship = Flagship;
        if (ship.Docked) return null;
        var forward = Unit(ship.Heading);
        return TargetRock(Local, ship.Position + forward * 13, forward, CutterReach(ship.Fit.Beam));
    }

    private static int CutterReach(Module cutter) => cutter switch
    {
        Module.DeepBeam => 362, Module.SplitBeam => 314, _ => 278
    };

    private static Rock? TargetRock(Sector sector, Vector2 origin, Vector2 forward, int reach)
    {
        Rock? closest = null;
        var distance = (float)reach;
        foreach (var candidate in sector.Rocks)
        {
            var delta = candidate.Position - origin;
            var along = Vector2.Dot(delta, forward);
            if (along < 0 || along - candidate.Radius >= distance) continue;
            var sideways = delta - forward * along;
            var tolerance = candidate.Radius + 18 + along * 0.04f;
            if (sideways.LengthSquared() >= tolerance * tolerance) continue;
            distance = Math.Max(0, along - candidate.Radius);
            closest = candidate;
        }
        return closest;
    }

    private static void AddDebris(Sector sector, Vector2 position, Vector2 velocity, Material material, int units)
    {
        if (sector.Flotsam.Count == MaximumDebris) sector.Flotsam.RemoveAt(0);
        sector.Flotsam.Add(new()
        {
            Position = position, Velocity = velocity, Material = material, Units = units, TicksLeft = 3600
        });
    }

    private void UpdateDebris(Sector sector, Ship ship)
    {
        for (var i = sector.Flotsam.Count - 1; i >= 0; i--)
        {
            var item = sector.Flotsam[i];
            if (--item.TicksLeft <= 0)
            {
                sector.Flotsam.RemoveAt(i);
                continue;
            }
            var offset = ship.Position - item.Position;
            var range = offset.LengthSquared();
            if (!ship.Docked && range < 128 * 128 && ship.Cargo.Total < ship.Capacity)
                item.Velocity += offset * StepTime * 3;
            item.Position += item.Velocity * StepTime;
            item.Velocity *= 0.985f;
            if (ship.Docked || range >= 26 * 26) continue;
            var quantity = Math.Min(item.Units, ship.Capacity - ship.Cargo.Total);
            if (quantity <= 0) continue;
            ship.Cargo = ship.Cargo.Add(item.Material, quantity);
            State.Progress.Collected += quantity;
            item.Units -= quantity;
            Emit(NoticeKind.Collect, item.Position, ship.Position, ship.Banner, item.Material);
            if (item.Units == 0) sector.Flotsam.RemoveAt(i);
        }
    }

    private ActionResult ToggleDock()
    {
        var ship = Flagship;
        if (ship.Docked)
        {
            ship.Docked = false;
            ship.Position = Unit(ship.Heading) * (BerthRadius - 22);
            Emit(NoticeKind.Dock, ship.Position, default, ship.Banner);
            return ActionResult.Accept("Clamps clear. Fly safe.");
        }
        if (!Accessible(ship.Banner, ship.Sector)) return ActionResult.Reject("No accessible berth in this sector.");
        if (ship.Position.LengthSquared() > BerthRadius * BerthRadius) return ActionResult.Reject("Approach the berth ring.");
        if (ship.Velocity.LengthSquared() > MaximumDockSpeed * MaximumDockSpeed) return ActionResult.Reject($"Brake to {MaximumDockSpeed} u/s or less to dock.");
        ship.Docked = true;
        ship.Velocity = default;
        ship.Position = new(0, 95);
        Emit(NoticeKind.Dock, ship.Position, default, ship.Banner);
        return ActionResult.Accept("Clamps secure. Station services online.");
    }

    private ActionResult TryJump(SectorId destination)
    {
        var ship = Flagship;
        if (!Valid(destination) || !Connected(ship.Sector, destination))
            return ActionResult.Reject("This drive needs a neighboring lane.");
        if (ship.Docked || ship.JumpCooldown > 0 ||
            Vector2.DistanceSquared(ship.Position, Gate(ship.Sector, destination)) > JumpRadius * JumpRadius)
            return ActionResult.Reject("Reach the selected jump marker first.");
        var from = ship.Sector;
        ship.Sector = destination;
        ship.Next = destination;
        ship.Position = Gate(destination, from) * 0.93f;
        ship.Heading = Angle(-ship.Position);
        ship.Velocity = Unit(ship.Heading) * 105;
        ship.JumpCooldown = 160;
        State.Shots.Clear();
        State.Progress.VisitedMask |= 1 << destination.Value;
        Emit(NoticeKind.Jump, ship.Position, default, ship.Banner);
        return ActionResult.Accept($"Lane clear. Entering {Catalog.Sector(destination).Name}.");
    }
}

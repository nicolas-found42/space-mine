using System.Numerics;

namespace FarClaim.Core;

public sealed partial class Campaign
{
    public const int CloudRadius = 96;
    public const int SkimSpeed = 65;
    public const int SkimHeat = 70;

    // Only the exposed ice sublimates. The cloud and the rock share one reserve.
    public Vector2 VaporCenter(Rock rock)
    {
        var orbit = (State.Tick % (TicksPerSecond * 60)) * MathF.Tau / (TicksPerSecond * 60);
        return rock.Position + Unit(rock.Id.Value * .67f + orbit) * (rock.Radius + 65);
    }

    public Rock? NearbyCloud()
    {
        var ship = Flagship;
        if (ship.Docked) return null;
        Rock? closest = null;
        var best = (float)CloudRadius * CloudRadius;
        foreach (var rock in Local.Rocks)
        {
            if (!rock.Scanned || rock.Material != Material.Ice) continue;
            var distance = Vector2.DistanceSquared(ship.Position, VaporCenter(rock));
            if (distance >= best) continue;
            closest = rock;
            best = distance;
        }
        return closest;
    }

    public static string? ScoopBlocker(Ship ship) =>
        ship.Velocity.LengthSquared() > SkimSpeed * SkimSpeed ? $"Brake below {SkimSpeed} u/s" :
        ship.Heat >= SkimHeat ? $"Cool below {SkimHeat}%" :
        ship.Fit.CargoGear.Intake(ship, Material.Ice) == 0 ? "Free intake for ice" : null;

    private void SkimVapor(Ship ship)
    {
        if (NearbyCloud() is not { } rock || ScoopBlocker(ship) != null) return;
        FlightDynamics.AddHeat(ship, StepTime * 14);
        if (++rock.CondenseTicks < TicksPerSecond) return;
        rock.CondenseTicks = 0;
        rock.Units--;
        if (rock.Units == 0) Local.Rocks.Remove(rock);
        ship.Cargo = ship.Cargo.Add(Material.Ice, 1);
        State.Progress.Condensed++;
        State.Progress.HandMined++;
        State.Progress.Collected++;
        Emit(NoticeKind.Collect, VaporCenter(rock), ship.Position, ship.Banner, Material.Ice);
    }
}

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
        return rock.Position + rock.VaporOffset + Unit(rock.Id.Value * .67f + orbit) * (rock.Shape.Extent + 65);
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

    // The HUD and the pilot use the same target decision. A blocked scoop must
    // still cool or brake instead of firing an empty beam and adding heat.
    public Rock? BulkCloud()
    {
        var cloud = NearbyCloud();
        if (cloud == null) return null;
        var ship = Flagship;
        var forward = Unit(ship.Heading);
        bool HasTarget(float across)
        {
            var origin = ship.Position + forward * 13 + RockBody.Perp(forward) * across;
            var reach = (float)ship.Fit.Tune.Reach(ship.Fit.Beam);
            return CastRocks(Local, origin, forward, reach) != null ||
                CutterBlocker(ship, origin, forward, ref reach) != null ||
                CastCargo(Local, origin, forward, ref reach) != null;
        }
        var aimed = ship.Fit.Beam == Module.ForkCutter
            ? HasTarget(-ForkOffset) || HasTarget(ForkOffset) : HasTarget(0);
        return aimed ? null : cloud;
    }

    public static string? ScoopBlocker(Ship ship) =>
        ship.Velocity.LengthSquared() > SkimSpeed * SkimSpeed ? $"Brake below {SkimSpeed} u/s" :
        ship.Heat >= SkimHeat ? $"Cool below {SkimHeat}%" :
        ship.Fit.CargoGear.Intake(ship, Material.Ice) == 0 ? "Free space for fuel ice" : null;

    private void SkimVapor(Ship ship, Rock rock)
    {
        if (ScoopBlocker(ship) != null) return;
        FlightDynamics.AddHeat(ship, StepTime * 14);
        if (++rock.CondenseTicks < TicksPerSecond) return;
        rock.CondenseTicks = 0;
        Extract(Local, rock, 1, ship.Position);
        ship.Cargo = ship.Cargo.Add(Material.Ice, 1);
        State.Progress.Condensed++;
        State.Progress.Collected++;
        Emit(NoticeKind.Collect, VaporCenter(rock), ship.Position, ship.Banner, Material.Ice);
    }
}

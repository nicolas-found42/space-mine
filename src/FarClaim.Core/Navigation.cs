using System.Numerics;

namespace FarClaim.Core;

public enum Maneuver { Manual, Match, Approach, Hold, Clockwise, Counterclockwise }
public readonly record struct FlightFix(Vector2 Position, Vector2 Velocity, float Clearance = 0);
public readonly record struct RelativeMotion(float Distance, float Closing, float Slip, float TurnSpeed);

public sealed partial class Campaign
{
    private static float DriveRating(Ship ship)
    {
        // A damaged drive retains emergency steerage for the trip home.
        var rating = Catalog.Part(ship.Fit.Drive).Rating * ship.Fit.Tune.Thrust() *
            Math.Max(.25f, OverheatOutputMultiplier(ship, Slot.Drive)) * SubsystemOutput(ship, Subsystem.Drive);
        return Suspended(ship) == HeatGuard.Drive ? rating * .25f : rating;
    }

    private float Authority => DriveRating(Flagship) * 128 / ManeuveringMass(Flagship) *
        FlightDynamics.Efficiency(Flagship.Heat);

    public FlightFix CloudFix(Rock rock)
    {
        var point = VaporCenter(rock);
        var normal = point - rock.Position - rock.VaporOffset;
        return new(point, (rock.Body?.Velocity ?? default) - rock.VaporOffset + new Vector2(-normal.Y, normal.X) * (MathF.Tau / 60));
    }

    public RelativeMotion MotionAt(FlightFix target, float range)
    {
        var offset = target.Position - Flagship.Position;
        var distance = offset.Length();
        var axis = distance > .01f ? offset / distance : Unit(Flagship.Heading);
        var relative = Flagship.Velocity - target.Velocity;
        return new(distance, Vector2.Dot(relative, axis), Vector2.Dot(relative, new(-axis.Y, axis.X)),
            MathF.Sqrt(Math.Max(range, target.Clearance) * Authority * SideJet));
    }

    // Lead around the nearest obstruction, then reacquire the original line on the next clear tick.
    private Vector2 ApproachVector(Vector2 axis, Vector2 right, float distance, float closing)
    {
        var nearest = distance;
        var detour = axis * closing;
        foreach (var rock in Local.Rocks)
        {
            var relative = rock.Position - Flagship.Position;
            var ahead = Vector2.Dot(relative, axis);
            var across = Vector2.Dot(relative, right);
            var margin = rock.Bounds + 60;
            if (ahead <= 0 || ahead >= nearest || Math.Abs(across) >= margin) continue;
            nearest = ahead;
            var offset = MathF.CopySign(margin + 30, across) - across;
            var bend = Vector2.Normalize(axis * ahead - right * offset);
            var pace = MathF.Sqrt(Authority * SideJet * ahead);
            detour = bend * Math.Min(closing, Math.Max(32, pace));
        }
        return detour;
    }

    // Return ordinary axis inputs so a recording needs no reference to a live target.
    public FlightInput Guide(FlightInput pilot, FlightFix target, Maneuver mode, float range)
    {
        var ship = Flagship;
        if (mode == Maneuver.Manual || ship.Docked || pilot.ManualOverride) return pilot;
        var motion = MotionAt(target, range);
        var axis = motion.Distance > .01f ? (target.Position - ship.Position) / motion.Distance : Unit(ship.Heading);
        var right = new Vector2(-axis.Y, axis.X);
        var thrust = Authority;
        var acceleration = thrust * SideJet;
        var desired = target.Velocity;
        if (mode != Maneuver.Match)
        {
            var radius = mode == Maneuver.Approach ? target.Clearance : Math.Max(target.Clearance, range);
            var error = motion.Distance - radius;
            var closing = Math.Min(Math.Abs(error) * 1.2f, MathF.Sqrt(acceleration * Math.Abs(error)));
            desired += mode == Maneuver.Approach && error > 0
                ? ApproachVector(axis, right, error, closing)
                : axis * MathF.CopySign(closing, error);
            if (mode is Maneuver.Clockwise or Maneuver.Counterclockwise)
            {
                var speed = .72f * motion.TurnSpeed;
                desired += right * (mode == Maneuver.Clockwise ? -speed : speed);
            }
        }
        var delta = desired - ship.Velocity;
        var forward = Unit(ship.Heading);
        var ahead = Vector2.Dot(delta, forward);
        var side = Vector2.Dot(delta, new(-forward.Y, forward.X));
        var effort = new Vector2(ahead < 0 ? ahead / ReverseJet : ahead, side / SideJet);
        var axes = effort / Math.Max(effort.Length(), thrust * .18f);
        var aim = mode != Maneuver.Match && motion.Distance > 10 ? target.Position : (Vector2?)null;
        return pilot with { Aim = aim, Thrust = axes.X, Strafe = axes.Y, Assist = FlightAssist.Free };
    }
}

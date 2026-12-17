using System.Numerics;

namespace FarClaim.Core;

public readonly record struct DriftTrack(float BrakeDistance, float ReverseDistance, RockId? Contact,
    float Distance, float ImpactIn);

public sealed partial class Campaign
{
    // Straight-line lookahead. The stop marker integrates the fitted brake, including overspeed.
    public DriftTrack PredictDrift()
    {
        var ship = Flagship;
        var speed = ship.Velocity.Length();
        if (ship.Docked || speed < 1) return default;
        var retention = ship.Fit.Rigs.Brake(BrakeRetention);
        var mass = ManeuveringMass(ship);
        var maximum = FlightDynamics.TopSpeed(DriveRating(ship), mass);
        var coast = ship.Velocity;
        var stop = 0f;
        while (coast.LengthSquared() > maximum * maximum)
        {
            coast = FlightDynamics.Govern(coast * retention, maximum);
            stop += coast.Length() * StepTime;
        }
        stop += coast.Length() * StepTime * retention / (1 - retention);
        var reverseAuthority = DriveRating(ship) * 128 / mass * FlightDynamics.Efficiency(ship.Heat) * ReverseJet;
        var reverse = speed * speed / (2 * reverseAuthority);
        var distance = speed * 2.5f;
        RockId? contact = null;
        foreach (var rock in Local.Rocks)
        {
            var offset = rock.Position - ship.Position;
            var hull = PilotClearance(ship);
            var reach = rock.Bounds + hull;
            var seconds = distance / speed;
            var relative = ship.Velocity - (rock.Body?.Velocity ?? default);
            var closest = Math.Clamp(Vector2.Dot(offset, relative) / Math.Max(.0001f, relative.LengthSquared()), 0, seconds);
            if ((offset - relative * closest).LengthSquared() <= (reach + 5) * (reach + 5) &&
                rock.Shape.ForecastContact(-offset, relative, hull, ref seconds))
            {
                contact = rock.Id;
                distance = seconds * speed;
            }
        }
        return new(stop, reverse, contact, distance, distance / speed);
    }
}

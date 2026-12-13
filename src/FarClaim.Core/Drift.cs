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
        var maximum = FlightDynamics.TopSpeed(DriveRating(ship), FlightDynamics.Mass(ship));
        var coast = ship.Velocity;
        var stop = 0f;
        while (coast.LengthSquared() > maximum * maximum)
        {
            coast = FlightDynamics.Govern(coast * retention, maximum);
            stop += coast.Length() * StepTime;
        }
        stop += coast.Length() * StepTime * retention / (1 - retention);
        var reverse = speed * speed / (2 * Authority * ReverseJet);
        var direction = ship.Velocity / speed;
        var distance = speed * 2.5f;
        RockId? contact = null;
        foreach (var rock in Local.Rocks)
        {
            var offset = rock.Position - ship.Position;
            var reach = rock.Bounds + 12;
            if (rock.Body is { } piece)
            {
                var seconds = distance / speed;
                var relative = ship.Velocity - piece.Velocity;
                var closest = Math.Clamp(Vector2.Dot(offset, relative) / Math.Max(.0001f, relative.LengthSquared()), 0, seconds);
                if ((offset - relative * closest).LengthSquared() <= (reach + 5) * (reach + 5) &&
                    piece.SweptContact(-offset, relative, 12, ref seconds))
                {
                    contact = rock.Id;
                    distance = seconds * speed;
                }
                continue;
            }
            var along = Vector2.Dot(offset, direction);
            if (along <= 0 || along > distance + reach) continue;
            var cross = offset.X * direction.Y - offset.Y * direction.X;
            var chord = reach * reach - cross * cross;
            if (chord <= 0) continue;
            var gap = Math.Max(0, along - MathF.Sqrt(chord));
            if (gap >= distance) continue;
            distance = gap;
            contact = rock.Id;
        }
        return new(stop, reverse, contact, distance, distance / speed);
    }
}

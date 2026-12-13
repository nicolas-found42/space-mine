using FarClaim.Core;
using System.Numerics;

namespace FarClaim.Scenarios;

internal static class FlightScenarios
{
    private static Campaign ClearSky()
    {
        var game = Campaign.New();
        game.Local.Rocks.Clear();
        var ship = game.Flagship;
        ship.Position = new(450, 0);
        ship.Heading = 0;
        ship.Velocity = default;
        return game;
    }

    public static void Drive()
    {
        var game = ClearSky();
        var ship = game.Flagship;
        var shield = ship.Shield;
        Check.Tick(game, 30, new() { Boost = true });
        var standard = ClearSky();
        Check.Tick(standard, 30, new() { Thrust = 1 });
        Check.That(ship.Velocity.X > standard.Flagship.Velocity.X * 2 && ship.Shield < shield &&
            ship.Heat > standard.Flagship.Heat && ship.DriveOutput.Boosting, "Burst missing or free.");
        ship.Shield = 0;
        game.Step(new() { Boost = true });
        Check.That(!ship.DriveOutput.Boosting, "Empty shield funded boost.");
        game = ClearSky();
        ship = game.Flagship;
        var travel = new FlightInput { Travel = true };
        Check.Tick(game, Campaign.TravelSpool - 1, travel);
        Check.That(ship.TravelTicks == Campaign.TravelSpool - 1 && ship.Velocity == default, "Early travel.");
        var copy = Campaign.Deserialize(game.Serialize());
        Check.Tick(copy, 110, travel);
        Check.Tick(game, 110, travel);
        Check.That(game.Digest() == copy.Digest() && ship.Velocity.X > Campaign.DescribeFlight(ship.Hull, ship.Fit, 0).MaximumSpeed,
            "Travel speed or saved charge diverged.");
        game.Step(travel with { Brake = true });
        Check.That(ship.TravelTicks == 0, "Brake did not drop travel.");
        ship.Heat = 100;
        game.Step(travel with { Boost = true });
        Check.That(ship.TravelTicks == 0 && !ship.DriveOutput.Boosting, "Heat lock failed.");
        game = ClearSky();
        ship = game.Flagship;
        ship.Velocity = new(180, 0);
        Check.Tick(game, 240, new() { Retro = true });
        Check.That(ship.Velocity.Length() < 1 && Math.Abs(ship.Heading) > 2.8f, "Retro did not flip and settle.");
    }

    public static void Jets()
    {
        var game = ClearSky();
        var ship = game.Flagship;
        game.Step(new() { Thrust = -1 });
        Check.That(ship.Velocity.X < 0 && ship.DriveOutput.Reverse > 0 && ship.DriveOutput.Thrust == 0, "Reverse jet failed.");
        ship.Velocity = default;
        ship.Heading = -MathF.PI / 2;
        Check.Tick(game, 30, new() { Strafe = 1 });
        Check.That(ship.Velocity.X > 5 && Math.Abs(ship.Velocity.Y) < .01f, "Jets ignored heading.");
        Check.Tick(game, 45, new() { Strafe = -1 });
        Check.That(ship.Velocity.X < 0 && ship.DriveOutput.Strafe < 0, "No opposite jet.");
        var bad = new FlightInput { Strafe = float.NaN };
        Check.That(!bad.IsFinite() && bad.Sanitized().IsIdle() && (bad with { Strafe = .1f }).WithDeadzone(.2f).IsIdle(),
            "Invalid or idle side axis survived.");
        var diagonal = ClearSky();
        var straight = ClearSky();
        diagonal.Step(new() { Thrust = 1, Strafe = 1 });
        straight.Step(new() { Thrust = 1 });
        Check.That(diagonal.Flagship.Velocity.Length() < straight.Flagship.Velocity.Length() &&
            diagonal.Flagship.Velocity.Y > 0, "Diagonal input exceeded engine budget.");
        ship.Velocity = new(70, 40);
        Check.Tick(game, 60, new() { Turn = 1, Assist = FlightAssist.Free });
        Check.That(ship.Velocity == new Vector2(70, 40), "Free drift lost momentum.");
        ship.Heading = ship.TurnSpeed = 0;
        Check.Tick(game, 60, new() { Assist = FlightAssist.Course });
        Check.That(Math.Abs(ship.Velocity.Y) < 4 && ship.Velocity.X > 60, "Course jets did not cancel slip.");
        Check.Tick(game, 120, new() { Assist = FlightAssist.Free, Brake = true });
        Check.That(ship.Velocity.Length() < 1, "Brake failed in free drift.");
    }
}

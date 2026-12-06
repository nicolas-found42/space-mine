using FarClaim.Core;
using System.Numerics;

namespace FarClaim.Scenarios;

internal sealed class Pilot(int seed)
{
    public Campaign Game { get; } = Campaign.New(seed);
    public List<ReplaySegment> Segments { get; } = [];
    public Ship Ship => Game.Flagship;

    public void Command(Command command)
    {
        Check.Give(Game, command);
        Segments.Add(new(0, default, [command]));
    }

    public void Tick(int count, FlightInput input = default, Action<Signal>? observe = null)
    {
        if (count == 0) return;
        Check.Tick(Game, count, input, observe);
        if (Segments.Count > 0 && Segments[^1] is { Commands.Length: 0, Capture: null } previous && previous.Input == input)
            Segments[^1] = previous with { Ticks = previous.Ticks + count };
        else Segments.Add(new(count, input, []));
    }

    public void ConfirmResume(int ticks, FlightInput input = default, string context = "late war")
    {
        var restored = Campaign.Deserialize(Game.Serialize());
        Check.Tick(restored, ticks, input);
        Tick(ticks, input);
        Check.That(restored.Digest() == Game.Digest(), $"Reopened campaign diverged during {context}.");
        Console.WriteLine($"    resumed identical {context} state across {ticks} ticks");
    }

    public void Mark(string caption)
    {
        Segments.Add(new(0, default, [], caption));
        Console.WriteLine($"  {Game.State.Tick / 60f,7:0.0}s  {caption,-28} {Game.Credits,6}c  fleet={Game.State.Ships.Count(ship => ship.Banner == Banner.Freehold)}");
    }

    public void FlyTo(Vector2 target, float radius = 22, float speed = 24)
    {
        var originSector = Ship.Sector;
        var fit = Campaign.DescribeFlight(Ship.Hull, Ship.Fit, Ship.Cargo.Total);
        var brakeHorizon = .87f * Campaign.StepTime * fit.BrakeRetention / (1 - fit.BrakeRetention);
        for (var attempt = 0; attempt < 440; attempt++)
        {
            Check.That(Ship.Sector == originSector && !Ship.Docked,
                $"Flight to {target} was interrupted in {Catalog.Sector(Ship.Sector).Name}: {Ship.Name}, hull {Ship.HitPoints:0}.");
            var delta = target - Ship.Position;
            var distance = delta.Length();
            var velocity = Ship.Velocity.Length();
            if (distance < radius && velocity < speed) return;
            var aim = target - Ship.Velocity * (distance > 100 ? 0.35f : 0.17f);
            var bearing = Campaign.Wrap(Campaign.Angle(aim - Ship.Position) - Ship.Heading);
            var brakingSpeed = Math.Min(38, speed * 0.85f);
            var brake = distance < radius + 20 + velocity * brakeHorizon && velocity > brakingSpeed ||
                velocity > 48 && Math.Abs(bearing) > 0.85f;
            var throttle = !brake && Math.Abs(bearing) < 0.58f && distance > radius * .68f ? distance < 70 ? 0.54f : 1 : 0;
            Tick(7, new(0, throttle, brake, false, false, false, aim));
        }
        throw new InvalidOperationException($"Autopilot timeout at {Ship.Position}, dest {target}, speed {Ship.Velocity.Length():F1}.");
    }

    public void Dock()
    {
        if (Ship.Docked) return;
        FlyTo(new(0, 104), 38, 75);
        Command(new Dock());
    }

    public void Undock()
    {
        if (Ship.Docked) Command(new Dock());
    }

    public void Travel(SectorId at)
    {
        Undock();
        for (var pass = 0; pass < Catalog.SectorCount && Ship.Sector != at; pass++)
        {
            Check.That(Game.FindLane(Ship.Sector, at, Banner.Freehold, false, out var next, out _) ||
                Game.FindLane(Ship.Sector, at, Banner.Freehold, true, out next, out _),
                "Autopilot cannot route to destination.");
            var gate = Campaign.Gate(Ship.Sector, next);
            FlyTo(gate, 125, 128);
            if (Ship.JumpCooldown > 0) Tick(Ship.JumpCooldown, new(0, 0, true, false, false, false));
            Command(new Jump(next));
        }
        Check.That(Ship.Sector == at, "Autopilot missed destination.");
    }

    public void Mine(Rock rock, int quantity)
    {
        Undock();
        var direction = rock.Position - Ship.Position;
        var ahead = direction.LengthSquared() < 100 ? Vector2.UnitX : Vector2.Normalize(direction);
        FlyTo(rock.Position - ahead * (rock.Radius + 37), 16);
        var initial = Ship.Cargo.Total;
        for (var i = 0; i < 85 && Ship.Cargo.Total < initial + quantity && Ship.Cargo.Total < Ship.Capacity; i++)
        {
            Tick(12, new(0, 0, true, i == 0, true, false, rock.Position));
            if (!Game.Local.Rocks.Contains(rock) && Game.Local.Flotsam.Count == 0) break;
        }
        Check.That(Ship.Cargo.Total > initial, $"No ore collected at {rock.Position}.");
    }

    public void FileAll()
    {
        while ((Game.State.Progress.Earned & ~Game.State.Progress.Settled) != 0)
            Command(new ClaimContract());
    }

    public void Write(string output)
    {
        Directory.CreateDirectory(output);
        new ReplayRecording(Game.State.Seed, Segments.ToArray(), Game.Digest()).Write(Path.Combine(output, "campaign.replay.json"));
    }
}

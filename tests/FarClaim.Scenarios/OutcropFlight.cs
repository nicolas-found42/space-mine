using System.Numerics;
using FarClaim.Core;

namespace FarClaim.Scenarios;

// Pilot for the filmed run. Start one fitted ship outside a naturally generated
// outcrop. After setup the only way the pilot changes the world is FlightInput.
internal sealed class OutcropFlight
{
    public Campaign Game { get; } = Campaign.Legacy(41731);
    public Rock Parent { get; }
    public Vector2 Origin { get; }
    public Rock[] Parts { get; private set; } = [];
    public int Mined { get; private set; }
    public int Split { get; private set; }
    private int resume;

    public OutcropFlight()
    {
        Parent = Game.Local.Rocks.Single(b => b.Radius > 70);
        Origin = Parent.Position;
        var ship = Game.Flagship;
        ship.Position = Origin - new Vector2(190, 0);
        ship.Fit = ship.Fit with { Beam = Module.DeepBeam, Core = Module.FluxCore };
    }

    public FlightInput Input(int tick)
    {
        var ship = Game.Flagship;
        if (tick < 60) return new() { Brake = true, Scan = tick == 20 };
        if (Split == 0) return new() { Pulse = true, Brake = true };
        int elapsed = tick - Split;
        if (elapsed is >= 185 and < 360 && ship.Position.X - Origin.X < 97 - ship.Velocity.X * .275f)
            return new() { Thrust = .66f };
        if (elapsed < 360 || tick < resume || Mined >= Parts.Length) return new() { Brake = true };
        var target = Parts[Mined];
        var aim = target.Shape.AimPoint(target.Position, ship.Position);
        var error = Campaign.Wrap(Campaign.Angle(aim - ship.Position) - ship.Heading);
        return new() { Aim = aim, Brake = true, Mine = Game.AimedRock() == target && Math.Abs(error) < .04f };
    }

    public void Observe(int tick, int previousYield)
    {
        if (Split == 0 && Game.State.Progress.CoresSplit > 0)
        {
            Split = tick;
            Parts = Game.Local.Rocks.Where(b => b.Body?.Source == Parent.Id.Value).OrderBy(b => b.Position.X).ToArray();
        }
        else if (Game.State.Progress.HandMined > previousYield)
        {
            Mined++;
            resume = tick + 40;
        }
    }
}

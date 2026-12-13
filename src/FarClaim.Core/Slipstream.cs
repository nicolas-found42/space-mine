using System.Numerics;

namespace FarClaim.Core;

public readonly record struct Slipstream(bool North, bool Surge, float Seconds)
{
    public const int HalfWidth = 145;
    public const int End = 1450;
    public const int Throat = 270;

    public float Center(float x) => (North ? -1 : 1) * (970 + 150 * MathF.Cos(x / 410));
    public float Strength(Vector2 point)
    {
        var entry = Math.Clamp((End - Math.Abs(point.X)) / 220, 0, 1);
        var offset = (point.Y - Center(point.X)) / HalfWidth;
        return entry * Math.Max(0, 1 - offset * offset);
    }

    public Vector2 Flow(float x)
    {
        var tangent = Vector2.Normalize(new Vector2(1, (North ? 1 : -1) * (150f / 410) * MathF.Sin(x / 410)));
        return tangent * (North ? 1 : -1);
    }

    public float Turbulence(float x) => Surge ? Math.Clamp((Throat - Math.Abs(x)) / 90, 0, 1) : 0;
}

public sealed partial class Campaign
{
    public Slipstream? Current
    {
        get
        {
            var biome = Catalog.Sector(Flagship.Sector).Biome;
            if (biome is not (Biome.Gas or Biome.Veil)) return null;
            var phase = (State.Tick + Flagship.Sector.Value * TicksPerSecond) % (18 * TicksPerSecond);
            var surge = phase >= 12 * TicksPerSecond;
            return new(biome == Biome.Veil, surge, ((surge ? 18 : 12) * TicksPerSecond - phase) * StepTime);
        }
    }

    private void RideCurrent(Ship ship)
    {
        if (Current is not { } stream) return;
        var strength = stream.Strength(ship.Position);
        if (strength <= 0) return;
        var x = ship.Position.X;
        var surge = stream.Turbulence(x);
        var flow = stream.Flow(x);
        var downstream = Vector2.Dot(ship.Velocity, flow);
        var push = Math.Clamp((550 - downstream) * .8f, 0, 220);
        var acceleration = flow * (push * (1 - surge) - surge * 260);
        acceleration.Y += (stream.North ? 1 : -1) * surge * 230;
        ship.Velocity += acceleration * (strength * StepTime * Math.Clamp(160 / FlightDynamics.Mass(ship), .55f, 1.4f));
        FlightDynamics.AddHeat(ship, surge * strength * 32 * StepTime);
    }
}

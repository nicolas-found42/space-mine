namespace FarClaim.Core;

public sealed class FlightClock
{
    public const int MaximumStepsPerUpdate = 8;
    private const double Step = 1.0 / Campaign.TicksPerSecond;
    private double debt;
    public double DiscardedSeconds { get; private set; }

    // How far real time has run past the last fixed step, as a fraction of a step. Rendering uses it to
    // interpolate; the simulation never reads it.
    public double Alpha => Math.Clamp(debt / Step, 0, 1);

    public int Advance(double elapsedSeconds)
    {
        if (!double.IsFinite(elapsedSeconds) || elapsedSeconds <= 0) return 0;
        var available = debt + elapsedSeconds;
        debt = Math.Min(available, Step * MaximumStepsPerUpdate);
        DiscardedSeconds += available - debt;
        var steps = Math.Min(MaximumStepsPerUpdate, (int)Math.Floor(debt / Step + 1e-9));
        debt = Math.Max(0, debt - steps * Step);
        return steps;
    }

    public void Reset()
    {
        debt = 0;
        DiscardedSeconds = 0;
    }
}

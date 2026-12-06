namespace FarClaim.Core;

public sealed class FlightClock
{
    public const int MaximumStepsPerUpdate = 8;
    private const double Step = 1.0 / Campaign.TicksPerSecond;
    private double debt;
    public double DiscardedSeconds { get; private set; }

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

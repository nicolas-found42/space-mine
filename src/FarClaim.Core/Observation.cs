namespace FarClaim.Core;

// Optional boundary observer used by tests to assert ordering, conservation and replay
// agreements. Observation must never consume RNG, mutate state or allocate persistent data.
public sealed record CampaignObservation(
    long Tick,
    string Stage,
    string Phase,
    string SourceId,
    string Actor,
    string Target,
    string Reason,
    string Before,
    string After);

public interface ICampaignObserver
{
    void Observe(CampaignObservation observation);
}

public sealed partial class Campaign
{
    private ICampaignObserver? observer;

    public ICampaignObserver? Observer => observer;

    public void SetObserver(ICampaignObserver? value) => observer = value;

    private void Observe(string stage, string phase, string sourceId, string actor, string target,
        string reason, string before, string after)
    {
        if (observer is null) return;
        observer.Observe(new CampaignObservation(State.Tick, stage, phase, sourceId, actor, target, reason, before, after));
    }

    private void ObserveStepStart()
    {
        if (observer is null) return;
        Observe("step", "start", "", "flagship", State.Flagship.Value.ToString(), State.TacticalPaused ? "paused" : "",
            $"tick={State.Tick}", "");
    }

    private void ObserveCommand(string source, string reason, string before, string after)
    {
        if (observer is null) return;
        Observe("command", "execute", source, "Freehold", "", reason, before, after);
    }
}

namespace FarClaim.Core;

// Research note 19: one action that copies a proven squadron. The clone keeps
// the source's home yard, standing order, hull targets, replacement designs
// and crest, starts with no members, and queues its first reinforcements.
public sealed record CloneSquadron(SquadronId Source) : FleetOrderCommand
{
    public override ActionResult ValidateShape() =>
        Source.Value <= 0 ? ActionResult.Reject("Select a squadron to clone.") : WellFormed;
}

public sealed partial class Campaign
{
    private const int SquadronNameLength = 32;

    public string CloneSquadronName(SquadronTemplate source)
    {
        string Fit(string suffix) =>
            (source.Name.Length + suffix.Length > SquadronNameLength
                ? source.Name[..(SquadronNameLength - suffix.Length)].TrimEnd()
                : source.Name) + suffix;
        var name = Fit(" II");
        return State.Squadrons?.Any(squad => squad.Name == name) == true ? Fit($" {State.NextSquadronId + 1}") : name;
    }

    private ActionResult CloneSquadronTemplate(CloneSquadron command)
    {
        if (FindSquadron(command.Source) is not { } source)
            return ActionResult.Reject("Squadron not found.");
        if (!Valid(source.HomeYard) || At(source.HomeYard).Port is not { Owner: Banner.Freehold } port || !port.Has(Facility.Shipyard))
            return ActionResult.Reject($"'{source.Name}' has lost its home shipyard. Create a new squadron at an owned yard.");
        var clone = new SquadronTemplate
        {
            Id = new(++State.NextSquadronId),
            Name = CloneSquadronName(source),
            Crest = source.Crest,
            HomeYard = source.HomeYard,
            StandingOrder = source.StandingOrder,
            TargetHulls = new(source.TargetHulls),
            Replacements = source.Replacements is { } plans ? new(plans) : null
        };
        State.Squadrons!.Add(clone);
        var queued = ReinforceSquadronTemplate(new ReinforceSquadron(clone.Id));
        var hulls = clone.TargetHulls.Values.Sum();
        return ActionResult.Accept(queued.Ok
            ? $"Cloned '{source.Name}' as '{clone.Name}' ({hulls} hulls). {queued.Message}"
            : $"Cloned '{source.Name}' as '{clone.Name}' ({hulls} hulls). {queued.Message} Reinforce it when a yard is idle.");
    }
}

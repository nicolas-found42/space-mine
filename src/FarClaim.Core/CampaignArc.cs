using System.Text.Json.Serialization;

namespace FarClaim.Core;

// Closes the ending screen. The tick names the ending being closed so a stale request cannot dismiss a later one.
public sealed record AcknowledgeEnding(long At) : Command;

public sealed partial class CampaignState
{
    // True once the player has closed the ending screen. The campaign keeps running afterwards.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool EndingAcknowledged { get; set; }
}

public sealed partial class Campaign
{
    // Tick of the ending the player has not closed yet, or null while the campaign is still open.
    public long? PendingEnding => !State.EndingAcknowledged && State.RatificationRecord is { } record ? record.Tick : null;

    private ActionResult AcknowledgeCampaignEnding(AcknowledgeEnding cmd)
    {
        if (PendingEnding is not { } at || at != cmd.At)
            return ActionResult.Reject("There is no matching ending to close.");
        State.EndingAcknowledged = true;
        return ActionResult.Accept("The charter office stays open. The frontier keeps running.");
    }

    private static bool ValidCampaignArc(CampaignState state) =>
        !state.EndingAcknowledged || state.RatificationRecord is not null;
}

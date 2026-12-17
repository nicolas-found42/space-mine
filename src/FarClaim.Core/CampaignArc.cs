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

    // Two hours of campaign time earns half the pace credit. Faster charters approach the full 300 points.
    public const int RatificationPaceSeconds = 7200;

    // Seventy percent comes from the civic standing that already scales charter dividends, thirty from pace.
    // Each lost Freehold hull costs ten points, up to 150. The floor is 1 so that 0 still marks an unscored record.
    private RatificationRecord ScoreRatification(RatificationRecord record)
    {
        var standing = Charter_ComputeCivicStanding(State.Progress.Earned, State.Progress.Settled);
        var seconds = record.Tick / (double)TicksPerSecond;
        var pace = RatificationPaceSeconds / (RatificationPaceSeconds + seconds);
        var raw = 1000 * (0.7 * standing + 0.3 * pace) - Math.Min(150, 10L * record.HullLosses);
        var score = (int)Math.Clamp(Math.Round(raw), 1, 1000);
        return record with { Score = score, Grade = RatificationGrade(score) };
    }

    public static string RatificationGrade(int score) => score switch
    {
        >= 850 => "S",
        >= 700 => "A",
        >= 550 => "B",
        >= 400 => "C",
        _ => "D"
    };

    private static bool ValidRatificationScore(RatificationRecord record) =>
        record.Score == 0 ? record.Grade is null : record.Score is >= 1 and <= 1000 && record.Grade == RatificationGrade(record.Score);

    private static bool ValidCampaignArc(CampaignState state) =>
        !state.EndingAcknowledged || state.RatificationRecord is not null;
}

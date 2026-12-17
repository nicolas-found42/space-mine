using System.Text.Json.Serialization;

namespace FarClaim.Core;

// Closes the ending screen. The tick names the ending being closed so a stale request cannot dismiss a later one.
public sealed record AcknowledgeEnding(long At) : Command;

// The registry withdrew the charter after a sustained insolvency. Credits is the balance at that moment.
public sealed record CharterRevocation(long Tick, int Credits);

public sealed partial class CampaignState
{
    // True once the player has closed the ending screen. The campaign keeps running afterwards,
    // except after an Ironman revocation, which can never be closed.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool EndingAcknowledged { get; set; }

    // Set the first time the Freehold holds a supplied claim. Revocation only applies after that,
    // so an opening without claims can never be revoked.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool HeldSuppliedClaim { get; set; }

    // Tick the current insolvency began, or zero while the Freehold is solvent.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public long InsolventSince { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CharterRevocation? Revocation { get; set; }
}

public sealed partial class Campaign
{
    // Tick of the ending the player has not closed yet, or null while the campaign is still open.
    public long? PendingEnding => State.EndingAcknowledged ? null : State.RatificationRecord?.Tick ?? State.Revocation?.Tick;

    // An Ironman revocation is final: the ending stays open and the save cannot be flown again.
    public bool EndingIsFinal => State.Revocation is not null && IsIronman;

    private ActionResult AcknowledgeCampaignEnding(AcknowledgeEnding cmd)
    {
        if (PendingEnding is not { } at || at != cmd.At)
            return ActionResult.Reject("There is no matching ending to close.");
        if (EndingIsFinal)
            return ActionResult.Reject("An Ironman revocation is final. Chart a new expedition.");
        if (State.Revocation is not null)
        {
            State.EndingAcknowledged = true;
            return ActionResult.Accept("Flying on without a charter. Ratification is closed to this campaign.");
        }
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

    // Below this balance with no supplied claim, the charter office opens a revocation review.
    public const int RevocationCreditFloor = 100;
    public const int RevocationGraceSeconds = 300;

    // Seconds until revocation while a review is open, otherwise null.
    public int? RevocationSecondsLeft => State.InsolventSince > 0 && State.Revocation is null
        ? (int)Math.Max(0, RevocationGraceSeconds - (State.Tick - State.InsolventSince) / TicksPerSecond)
        : null;

    private int SuppliedClaimCount()
    {
        var count = 0;
        foreach (var sector in State.Sectors)
            if (sector.Controller == Banner.Freehold && Supplied(sector.Id)) count++;
        return count;
    }

    // Runs once a second. Any supplied claim or a balance at the floor closes the review at once.
    private void StepCharterSolvency()
    {
        if (State.Progress.Won || State.Revocation is not null) return;
        var supplied = SuppliedClaimCount();
        if (supplied > 0) State.HeldSuppliedClaim = true;
        if (!State.HeldSuppliedClaim || supplied > 0 || Credits >= RevocationCreditFloor)
        {
            if (State.InsolventSince > 0)
                Report("Charter review closed. The Freehold is solvent again.", NoticeKind.Claim);
            State.InsolventSince = 0;
            return;
        }
        if (State.InsolventSince == 0)
        {
            State.InsolventSince = Math.Max(1, State.Tick);
            Report($"Charter review: no supplied claim and under {RevocationCreditFloor} cr. Supply a claim or raise " +
                $"{RevocationCreditFloor} cr within {RevocationGraceSeconds / 60} min or the charter is revoked.", NoticeKind.Alert);
            return;
        }
        var left = RevocationSecondsLeft ?? 0;
        if (left is 120 or 30)
            Report($"Charter review: {left} s until revocation. Supply a claim or raise {RevocationCreditFloor} cr.", NoticeKind.Alert);
        if (left > 0) return;
        State.Revocation = new(State.Tick, Credits);
        State.InsolventSince = 0;
        Report("The registry revoked the Freehold charter. No supplied claim, no solvent treasury.", NoticeKind.Alert);
    }

    private static bool ValidCampaignArc(CampaignState state)
    {
        if (state.InsolventSince < 0 || state.InsolventSince > state.Tick ||
            state.InsolventSince > 0 && (!state.HeldSuppliedClaim || state.Revocation is not null || state.Progress.Won))
            return false;
        if (state.Revocation is { } revoked &&
            (revoked.Tick < 1 || revoked.Tick > state.Tick || revoked.Credits >= RevocationCreditFloor ||
             !state.HeldSuppliedClaim || state.Progress.Won || state.RatificationRecord is not null ||
             state.EndingAcknowledged && state.Config?.Ironman == true))
            return false;
        return !state.EndingAcknowledged || state.RatificationRecord is not null || state.Revocation is not null;
    }
}

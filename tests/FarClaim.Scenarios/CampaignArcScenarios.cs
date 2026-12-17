using FarClaim.Core;

namespace FarClaim.Scenarios;

internal static class CampaignArcScenarios
{
    // Seven supplied claims, a filed corridor proof and a hold one second short of ratification.
    internal static Campaign NearlyRatified()
    {
        var game = CareerProgressionScenarios.Corridor(7, crises: false);
        game.State.Progress.Delivered = 250;
        game.State.Progress.Captures = 1;
        var offer = game.QuoteCorridorProof(CorridorEvidence.ReserveEndurance)
            ?? throw new InvalidOperationException("No corridor proof offered.");
        Check.Give(game, new PledgeCorridor(offer.Mode, offer.First, offer.Second));
        game.At(offer.First).Port!.SupplySeconds = game.At(offer.Second).Port!.SupplySeconds = 1;
        game.State.Progress.CampaignHolds = game.QuoteRatification(game.State.RatificationPath).HoldSeconds - 1;
        return game;
    }

    public static void Ending()
    {
        var game = NearlyRatified();
        Check.That(game.PendingEnding is null && !game.Execute(new AcknowledgeEnding(0)).Ok,
            "An ending was pending or closable before ratification.");
        Check.Tick(game, Campaign.TicksPerSecond);
        Check.That(game.State.Progress.Won && game.State.RatificationRecord is { } record && game.PendingEnding == record.Tick,
            "Ratification did not open the ending.");
        var at = game.PendingEnding!.Value;
        Check.That(!game.Execute(new AcknowledgeEnding(at - 1)).Ok && game.PendingEnding == at,
            "A stale tick closed the ending.");

        var reopened = Campaign.Deserialize(game.Serialize());
        Check.That(reopened.PendingEnding == at, "The unseen ending was lost across a save.");
        Check.Give(reopened, new AcknowledgeEnding(at));
        Check.That(reopened.PendingEnding is null && reopened.State.EndingAcknowledged &&
            !reopened.Execute(new AcknowledgeEnding(at)).Ok, "Closing the ending did not stick or could repeat.");
        var tick = reopened.State.Tick;
        Check.Tick(reopened, 5 * Campaign.TicksPerSecond);
        Check.That(reopened.State.Tick == tick + 5 * Campaign.TicksPerSecond && reopened.PendingEnding is null &&
            Campaign.Deserialize(reopened.Serialize()).State.EndingAcknowledged,
            "The campaign did not keep running after the ending, or the closed ending reopened.");

        var forged = Campaign.New();
        forged.State.EndingAcknowledged = true;
        var rejected = false;
        try { Campaign.Deserialize(forged.Serialize()); }
        catch (InvalidDataException) { rejected = true; }
        Check.That(rejected, "A save that closed an ending it never reached was accepted.");
    }

    public static void Score()
    {
        var fast = NearlyRatified();
        var slow = NearlyRatified();
        slow.State.Tick += 6 * 3600 * Campaign.TicksPerSecond;
        var costly = NearlyRatified();
        costly.Of(Banner.Freehold).Losses = 4;
        foreach (var game in new[] { fast, slow, costly }) Check.Tick(game, Campaign.TicksPerSecond);
        Check.That(fast.State.RatificationRecord is { Score: > 0 and <= 1000, Grade: { } grade } record &&
            grade == Campaign.RatificationGrade(record.Score), "Ratification did not record a bounded score and matching grade.");
        var best = fast.State.RatificationRecord!;
        Check.That(slow.State.RatificationRecord!.Score < best.Score && slow.State.RatificationRecord.Tick > best.Tick,
            "A six-hour slower ratification did not score lower.");
        Check.That(costly.State.RatificationRecord!.Score == best.Score - 40,
            $"Four hull losses cost {best.Score - costly.State.RatificationRecord.Score} points instead of 40.");
        Check.That(Campaign.RatificationGrade(850) == "S" && Campaign.RatificationGrade(849) == "A" &&
            Campaign.RatificationGrade(399) == "D", "Grade thresholds moved.");
        Check.That(Campaign.Deserialize(fast.Serialize()).State.RatificationRecord == best, "The score changed across a save.");

        static bool Loads(Campaign game)
        {
            try { Campaign.Deserialize(game.Serialize()); return true; }
            catch (InvalidDataException) { return false; }
        }
        fast.State.RatificationRecord = best with { Grade = best.Grade == "S" ? "A" : "S" };
        Check.That(!Loads(fast), "A save whose grade disagrees with its score was accepted.");
        fast.State.RatificationRecord = best with { Score = 1001, Grade = "S" };
        Check.That(!Loads(fast), "A save with an out-of-range score was accepted.");
        fast.State.RatificationRecord = best with { Score = 0, Grade = null };
        Check.That(Loads(fast), "A ratification filed before scoring no longer loads.");
    }

    static bool Loads(Campaign game)
    {
        try { Campaign.Deserialize(game.Serialize()); return true; }
        catch (InvalidDataException) { return false; }
    }

    static bool Logged(Campaign game, string start) =>
        game.State.Log.Any(entry => entry.Text.StartsWith(start, StringComparison.Ordinal));

    // Two supplied claims, then every relay pulled so the Freehold holds none, and a balance under the floor.
    static Campaign Insolvent(bool ironman = false)
    {
        var game = CareerProgressionScenarios.Corridor(2, crises: false);
        if (ironman) game.State.Config!.Ironman = true;
        Check.Tick(game, Campaign.TicksPerSecond);
        Check.That(game.State.HeldSuppliedClaim && game.State.InsolventSince == 0, "Supplied claims were not recorded.");
        foreach (var sector in game.State.Sectors.Where(s => s.Port is { Owner: Banner.Freehold }))
            sector.Port!.Facilities &= ~Facilities.Relay;
        game.Of(Banner.Freehold).Credits = 40;
        return game;
    }

    public static void Revocation()
    {
        var opening = Campaign.New();
        opening.Of(Banner.Freehold).Credits = 0;
        foreach (var sector in opening.State.Sectors.Where(s => s.Port is not null)) sector.Port!.Facilities &= ~Facilities.Relay;
        Check.Tick(opening, (Campaign.RevocationGraceSeconds + 30) * Campaign.TicksPerSecond);
        Check.That(!opening.State.HeldSuppliedClaim && opening.State.Revocation is null && opening.State.InsolventSince == 0,
            "A broke opening that never held a supplied claim was put under review.");

        var game = Insolvent();
        Check.Tick(game, Campaign.TicksPerSecond);
        Check.That(game.State.InsolventSince > 0 && game.RevocationSecondsLeft is > 290 and <= 300 &&
            Logged(game, "Charter review: no supplied claim"), "Insolvency without claims did not open a warned review.");
        Check.Tick(game, 60 * Campaign.TicksPerSecond);
        game.Of(Banner.Freehold).Credits = Campaign.RevocationCreditFloor;
        Check.Tick(game, Campaign.TicksPerSecond);
        Check.That(game.State.InsolventSince == 0 && game.RevocationSecondsLeft is null && Logged(game, "Charter review closed"),
            "Reaching the credit floor did not close the review.");

        game.Of(Banner.Freehold).Credits = 10;
        Check.Tick(game, (Campaign.RevocationGraceSeconds - 100) * Campaign.TicksPerSecond);
        Check.That(game.State.Revocation is null && Logged(game, "Charter review: 120 s until revocation"),
            "The two-minute warning did not arrive before revocation.");
        var reopened = Campaign.Deserialize(game.Serialize());
        Check.That(reopened.RevocationSecondsLeft == game.RevocationSecondsLeft, "The review clock changed across a save.");
        Check.Tick(game, 110 * Campaign.TicksPerSecond);
        Check.That(game.State.Revocation is { } revoked && revoked.Credits == 10 && game.PendingEnding == revoked.Tick &&
            Logged(game, "Charter review: 30 s") && Logged(game, "The registry revoked"),
            "A sustained insolvency did not revoke the charter after its warnings.");
        game.State.Progress.Delivered = 400;
        game.State.Progress.CampaignHolds = 179;
        Check.Tick(game, 2 * Campaign.TicksPerSecond);
        Check.That(!game.State.Progress.Won && game.State.RatificationRecord is null, "A revoked charter could still ratify.");
        var at = game.PendingEnding!.Value;
        var standard = Campaign.Deserialize(game.Serialize());
        Check.Give(standard, new AcknowledgeEnding(at));
        Check.That(standard.PendingEnding is null && Loads(standard), "A standard revocation could not be closed to fly on.");

        var ironman = Insolvent(ironman: true);
        Check.Tick(ironman, (Campaign.RevocationGraceSeconds + 2) * Campaign.TicksPerSecond);
        Check.That(ironman.State.Revocation is not null && ironman.EndingIsFinal, "The Ironman campaign was not revoked.");
        var final = ironman.PendingEnding!.Value;
        Check.That(!ironman.Execute(new AcknowledgeEnding(final)).Ok && Campaign.Deserialize(ironman.Serialize()).PendingEnding == final,
            "An Ironman revocation could be closed or did not survive a save.");
        ironman.State.EndingAcknowledged = true;
        Check.That(!Loads(ironman), "A save that closed an Ironman revocation was accepted.");

        var recovered = Insolvent();
        Check.Tick(recovered, 200 * Campaign.TicksPerSecond);
        foreach (var sector in recovered.State.Sectors.Where(s => s.Port is { Owner: Banner.Freehold }))
        {
            sector.Port!.Facilities |= Facilities.Relay;
            sector.Port.SupplySeconds = 20;
            sector.Controller = Banner.Freehold;
            sector.ControlSeconds = Campaign.MaximumClaimStrength;
        }
        Check.Tick(recovered, 3 * Campaign.TicksPerSecond);
        Check.That(recovered.State.InsolventSince == 0 && recovered.State.Revocation is null,
            "Restoring a supplied claim did not close the review.");
    }
}

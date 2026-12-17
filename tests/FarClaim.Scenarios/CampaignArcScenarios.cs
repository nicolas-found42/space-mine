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
}

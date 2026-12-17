using FarClaim.Core;
using Microsoft.Xna.Framework.Input;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    // Frames 52 and 53 of the helm probe: the ratification ending opens by itself, then each exit works.
    private void ProbeCampaignEnding(int frame, Action<string> click)
    {
        switch (frame)
        {
            case 52:
                campaign = Campaign.New();
                SelectShip(campaign.Flagship);
                Navigate(Deck.Cockpit);
                campaign.State.Progress.Won = true;
                campaign.State.Tick = 2 * 3600 * Campaign.TicksPerSecond + 754 * Campaign.TicksPerSecond;
                campaign.State.RatificationRecord = new(campaign.State.Tick, campaign.State.RatificationPath, 412, 9, 1, 2, null,
                    Score: 742, Grade: Campaign.RatificationGrade(742));
                RunTicks(Campaign.StepTime, default);
                if (deck != Deck.Ending || campaign.PendingEnding is null)
                    throw new InvalidOperationException("Ratification did not open the ending screen.");
                captureNext = "170-campaign-ending";
                break;
            case 53:
                if (hotspots.Count(item => item.Label is "CONTINUE PLAYING [ENTER]" or "RETURN TO TITLE") != 2)
                    throw new InvalidOperationException("The ending did not offer both Continue Playing and Return to Title.");
                click("RETURN TO TITLE");
                if (deck != Deck.Setup || campaign.PendingEnding is not null || !campaign.State.EndingAcknowledged)
                    throw new InvalidOperationException("Return to Title did not close the ending and open the expedition chart.");
                campaign.State.EndingAcknowledged = false;
                Navigate(Deck.Cockpit);
                RunTicks(Campaign.StepTime, default);
                if (deck != Deck.Ending) throw new InvalidOperationException("An unseen ending did not reopen.");
                ReadInput(0, default, default, true);
                ReadInput(0, new KeyboardState(Keys.Enter), default, true);
                ReadInput(0, default, default, true);
                if (deck != Deck.Charter || campaign.PendingEnding is not null)
                    throw new InvalidOperationException("Enter did not continue the campaign from the ending.");
                RunTicks(Campaign.StepTime, default);
                if (deck == Deck.Ending) throw new InvalidOperationException("A closed ending reopened.");
                branch = Branch.Security;
                campaign.State.Progress.Earned |= 1UL << Campaign.RatificationAward;
                campaign.State.Progress.Settled |= 1UL << Campaign.RatificationAward;
                captureNext = "171-career-postcard";
                Console.WriteLine("Ratification opened the ending; Return to Title and Continue Playing both closed it once.");
                break;
        }
    }
}

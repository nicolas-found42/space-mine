using FarClaim.Core;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    public const string SeedPlaytestVariable = "FAR_CLAIM_SEED_PLAYTEST";

    // Prepares the fresh team in a packaged playtest folder. It takes the same steps a controller player takes on
    // a first launch, through the same code: FIRST RUN CONTROLLER on the picker, the Setup screen's campaign seed,
    // then START GUIDED CAMPAIGN on the First shift briefing. The campaign is saved and the game quits. Only a
    // playtest build honours the variable, only on an empty progress folder, and it changes no rule.
    private bool SeedPlaytestTeam()
    {
#if FAR_CLAIM_PLAYTEST
        var requested = Environment.GetEnvironmentVariable("FAR_CLAIM_SEED_PLAYTEST");
        if (string.IsNullOrWhiteSpace(requested) || probeDirectory is not null || virtualPad is not null) return false;
        if (!int.TryParse(requested, out var seed))
        {
            Console.Error.WriteLine($"{SeedPlaytestVariable} must be a signed integer seed. Got '{requested}'.");
            ProbeExitCode = 2;
        }
        else if (deck != Deck.FirstRun || Campaign.HasSave(saveFile))
        {
            Console.Error.WriteLine($"{SeedPlaytestVariable} needs an empty progress folder: {GameSettings.Folder}");
            ProbeExitCode = 3;
        }
        else
        {
            ChooseFirstRun(null);
            setup.Seed = seed;
            LeaveTraining(skip: false);
            Console.WriteLine($"Seeded playtest team: seed {seed}, tick {campaign.State.Tick}, digest {campaign.Digest()}, save {saveFile}");
        }
        Exit();
        return true;
#else
        return false;
#endif
    }
}

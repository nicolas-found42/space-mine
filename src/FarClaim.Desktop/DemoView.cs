using FarClaim.Core;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private void CheckDemoEnd()
    {
        if (!demoMode || demoEnded || !campaign.DemoComplete) return;
        if (probeDirectory is null && saveProtection == SaveProtection.None) Save(announce: false);
        demoEnded = true;
        whatsNewOpen = false;
        toastSeconds = 0;
        flightClock.Reset();
        Navigate(Deck.Setup);
    }

    private void DrawDemoEnd()
    {
        Surface(new(256, 174, 928, 528));
        Label("END OF DEMO", 309, 236);
        draw.Head(campaign.DemoPassageDone ? "Passage complete" : "Your watch is over", 306, 279, 54, Ink.Text);
        Label($"{campaign.DemoChartersEarned} / {Campaign.DemoCharterCount} Passage charters · {ElapsedLabel(campaign.State.Tick)}", 310, 367, Ink.Text);
        Label("The full campaign takes your crew beyond the opening contracts.", 310, 440);
        Label("Build a refinery, defend supply lines and ratify a seven-sector claim.", 310, 468);
        Control(new(310, 581, 492, 56), "CHART ANOTHER EXPEDITION", () => demoEnded = false,
            style: ControlStyle.Primary, primaryFocus: true);
        Control(new(828, 581, 296, 56), "QUIT DEMO", Exit);
    }
}

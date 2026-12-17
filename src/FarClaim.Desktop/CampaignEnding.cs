using FarClaim.Core;
using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    // A pending recovery screen goes first; the ending waits until the pilot is back in a hull.
    private void OpenPendingEnding()
    {
        if (deck is Deck.Ending or Deck.Recovery or Deck.Setup || campaign.PendingEnding is null ||
            campaign.State.Progress.LastRecovery is { Acknowledged: false }) return;
        EndDesign();
        laneLocked = false;
        claimCourse = null;
        effects.Clear();
        flightClock.Reset();
        toastSeconds = 0;
        Navigate(Deck.Ending);
    }

    private bool CloseEnding()
    {
        if (campaign.PendingEnding is not { } at || !Apply(new AcknowledgeEnding(at)).Ok) return false;
        campaignDirty = true;
        saveRevision++;
        return true;
    }

    private void ContinueAfterEnding()
    {
        if (!CloseEnding()) return;
        Navigate(Deck.Charter);
    }

    // The title is the expedition chart. Save first: leaving from the chart screen does not write the campaign.
    private void ReturnToTitle()
    {
        if (!CloseEnding()) return;
        if (probeDirectory is null && saveProtection == SaveProtection.None) Save(announce: false);
        Navigate(Deck.Setup);
    }

    private void DrawEnding()
    {
        if (campaign.State.RatificationRecord is not { } record) return;
        var terms = campaign.QuoteRatification(record.Path);
        Surface(new(299, 170, 842, 590), Ink.Mint);
        CutFill(new(326, 192, 788, 176), 8, Ink.Mix(Instrument, Ink.Mint, .14f));
        for (var stripe = 0; stripe < 11; stripe++)
        {
            var x = 341 + stripe * 9;
            draw.Line(new(x, 205), new(x + 7, 194), Ink.Alpha(Ink.Mint, 135), 2);
        }
        Section("CHARTER RATIFIED", 343, 211, Ink.Mint, Mark.Charter);
        draw.Head("The Far Claim stands", 342, 246, 52, Ink.Text);
        DrawTrimmed($"Ratified under the {terms.Name}. The registry seals the frontier.", 343, 322, 752, 17, Ink.Dim);
        Metric(new(343, 398, 238, 60), "DELIVERED", $"{record.Delivered:N0} T", Ink.Text);
        Metric(new(601, 398, 238, 60), "FREIGHT CONTRACTS", $"{record.FreightContracts:N0}", Ink.Text);
        Metric(new(859, 398, 238, 60), "HULL LOSSES", $"{record.HullLosses:N0}", record.HullLosses == 0 ? Ink.Mint : Ink.Amber);
        Metric(new(343, 480, 238, 60), "CAPTURES", $"{record.Captures:N0}", Ink.Text);
        Metric(new(601, 480, 238, 60), "SEED", $"{campaign.State.Seed}", Ink.Text);
        Metric(new(859, 480, 238, 60), "BALANCE", $"{campaign.Credits:N0} CR", Ink.Text);
        DrawTrimmed("Keep flying this frontier, or chart a new expedition from the title.",
            343, 600, 752, 15, Ink.Dim);
        Control(new(343, 664, 400, 48), "CONTINUE PLAYING [ENTER]", ContinueAfterEnding,
            style: ControlStyle.Primary, glyph: Mark.Pilot, primaryFocus: true);
        Control(new(763, 664, 334, 48), "RETURN TO TITLE", ReturnToTitle, glyph: Mark.Menu);
    }
}

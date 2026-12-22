using FarClaim.Core;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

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
        // This screen opens on a simulation tick. A cursor left over an old
        // console must not intercept the first press of Continue Playing.
        menuPointer = null;
        Navigate(Deck.Ending);
    }

    private bool CloseEnding()
    {
        if (campaign.EndingIsFinal) return true;
        if (campaign.PendingEnding is not { } at || !Apply(new AcknowledgeEnding(at)).Ok) return false;
        campaignDirty = true;
        saveRevision++;
        return true;
    }

    private void ContinueAfterEnding()
    {
        if (campaign.EndingIsFinal || !CloseEnding()) return;
        Navigate(campaign.State.Revocation is null ? Deck.Charter : Deck.Cockpit);
    }

    // The title is the expedition chart. Save first: leaving from the chart screen does not write the campaign.
    private void ReturnToTitle()
    {
        if (!CloseEnding()) return;
        if (probeDirectory is null && saveProtection == SaveProtection.None) Save(announce: false);
        Navigate(Deck.Setup);
    }

    private static string ElapsedLabel(long ticks)
    {
        var seconds = Math.Max(0, ticks / Campaign.TicksPerSecond);
        return seconds >= 3600 ? $"{seconds / 3600} h {seconds / 60 % 60:00} m" : $"{seconds / 60} m {seconds % 60:00} s";
    }

    private void DrawRevocation(CharterRevocation revoked)
    {
        Surface(new(299, 170, 842, 590));
        draw.Text("CHARTER REVOKED", 343, 214, 17, Ink.Red);
        draw.Head("The registry withdrew the claim", 342, 246, 46, Ink.Text);
        DrawTrimmed($"No supplied claim and under {Campaign.RevocationCreditFloor} cr for " +
            $"{Campaign.RevocationGraceSeconds / 60} minutes.", 343, 322, 752, 17, Ink.Dim);
        var progress = campaign.State.Progress;
        draw.Rect(343, 372, 754, 1, Ink.Line);
        Metric(new(343, 398, 238, 60), "DELIVERED", $"{progress.Delivered:N0} T", Ink.Text);
        Metric(new(601, 398, 238, 60), "HULL LOSSES", $"{campaign.Of(Banner.Freehold).Losses:N0}", Ink.Text);
        Metric(new(859, 398, 238, 60), "BALANCE AT REVOCATION", $"{revoked.Credits:N0} CR", Ink.Red);
        Metric(new(343, 480, 238, 60), "CAPTURES", $"{progress.Captures:N0}", Ink.Text);
        Metric(new(601, 480, 238, 60), "ELAPSED", ElapsedLabel(revoked.Tick), Ink.Text);
        Metric(new(859, 480, 238, 60), "SEED", $"{campaign.State.Seed}", Ink.Text);
        if (campaign.EndingIsFinal)
        {
            DrawTrimmed("Ironman: this revocation is final. The save cannot be flown again.", 343, 600, 752, 15, Ink.Amber);
            Control(new(343, 664, 754, 48), "RETURN TO TITLE [ENTER]", ReturnToTitle,
                style: ControlStyle.Primary, primaryFocus: true,
                visible: controllerActive ? "RETURN TO TITLE" : null, shortcut: controllerActive ? PadLabel(Buttons.A) : null);
            return;
        }
        DrawTrimmed("You may fly on without a charter. Ratification is closed to this campaign.", 343, 600, 752, 15, Ink.Dim);
        Control(new(343, 664, 400, 48), "FLY ON [ENTER]", ContinueAfterEnding,
            style: ControlStyle.Primary, primaryFocus: true,
            visible: controllerActive ? "FLY ON" : null, shortcut: controllerActive ? PadLabel(Buttons.A) : null);
        Control(new(763, 664, 334, 48), "RETURN TO TITLE", ReturnToTitle);
    }

    private void DrawEnding()
    {
        if (campaign.State.Revocation is { } revoked)
        {
            DrawRevocation(revoked);
            return;
        }
        if (campaign.State.RatificationRecord is not { } record) return;
        var terms = campaign.QuoteRatification(record.Path);
        Surface(new(299, 170, 842, 590));
        draw.Text("CHARTER RATIFIED", 343, 214, 17, Ink.Mint);
        draw.Head("The Far Claim stands", 342, 246, 52, Ink.Text);
        if (record.Grade is { } grade)
        {
            var tint = grade is "S" or "A" ? Ink.Mint : grade == "B" ? Ink.Text : Ink.Amber;
            Fill(new(906, 207, 190, 144), Ink.Raised);
            draw.Center("GRADE", new(1001, 217), 15, Ink.Dim);
            var size = 72 / draw.UiScale;
            draw.Head(grade, 1001 - draw.Display.Measure(grade, size) / 2, 234, size, tint);
            draw.Center($"{record.Score:N0} / 1,000", new(1001, 317), 17, Ink.Text);
        }
        DrawTrimmed($"Ratified under the {terms.Name}.", 343, 322, 548, 17, Ink.Dim);
        draw.Rect(343, 372, 754, 1, Ink.Line);
        Metric(new(343, 398, 238, 60), "DELIVERED", $"{record.Delivered:N0} T", Ink.Text);
        Metric(new(601, 398, 238, 60), "FREIGHT CONTRACTS", $"{record.FreightContracts:N0}", Ink.Text);
        Metric(new(859, 398, 238, 60), "HULL LOSSES", $"{record.HullLosses:N0}", record.HullLosses == 0 ? Ink.Mint : Ink.Amber);
        Metric(new(343, 480, 238, 60), "CAPTURES", $"{record.Captures:N0}", Ink.Text);
        Metric(new(601, 480, 238, 60), "ELAPSED", ElapsedLabel(record.Tick), Ink.Text);
        Metric(new(859, 480, 238, 60), "BALANCE", $"{campaign.Credits:N0} CR", Ink.Text);
        DrawTrimmed(settings.GuidedCampaign && CurrentLesson() is var next && next != 23
            ? $"Continue Playing to learn {Lessons[next]} in this company."
            : "Keep flying this frontier, or chart a new expedition from the title.",
            343, 600, 752, 15, Ink.Dim);
        Control(new(343, 664, 400, 48), "CONTINUE PLAYING [ENTER]", ContinueAfterEnding,
            style: ControlStyle.Primary, primaryFocus: true,
            visible: controllerActive ? "CONTINUE PLAYING" : null, shortcut: controllerActive ? PadLabel(Buttons.A) : null);
        Control(new(763, 664, 334, 48), "RETURN TO TITLE", ReturnToTitle);
    }
}

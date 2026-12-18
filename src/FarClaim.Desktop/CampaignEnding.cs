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
        return seconds >= 3600 ? $"{seconds / 3600} H {seconds / 60 % 60:00} M" : $"{seconds / 60} M {seconds % 60:00} S";
    }

    private void DrawRevocation(CharterRevocation revoked)
    {
        Surface(new(299, 170, 842, 590), Ink.Red);
        CutFill(new(326, 192, 788, 176), 8, Ink.Mix(Instrument, Ink.Red, .15f));
        for (var stripe = 0; stripe < 11; stripe++)
        {
            var x = 341 + stripe * 9;
            draw.Line(new(x, 205), new(x + 7, 194), Ink.Alpha(Ink.Red, 135), 2);
        }
        Section("CHARTER REVOKED", 343, 211, Ink.Red, Mark.Warning);
        draw.Head("The registry withdrew the claim", 342, 246, 46, Ink.Text);
        DrawTrimmed($"No supplied claim and under {Campaign.RevocationCreditFloor} cr for " +
            $"{Campaign.RevocationGraceSeconds / 60} minutes.", 343, 322, 752, 17, Ink.Dim);
        var progress = campaign.State.Progress;
        Metric(new(343, 398, 238, 60), "DELIVERED", $"{progress.Delivered:N0} T", Ink.Text);
        Metric(new(601, 398, 238, 60), "HULL LOSSES", $"{campaign.Of(Banner.Freehold).Losses:N0}", Ink.Amber);
        Metric(new(859, 398, 238, 60), "BALANCE AT REVOCATION", $"{revoked.Credits:N0} CR", Ink.Red);
        Metric(new(343, 480, 238, 60), "CAPTURES", $"{progress.Captures:N0}", Ink.Text);
        Metric(new(601, 480, 238, 60), "ELAPSED", ElapsedLabel(revoked.Tick), Ink.Text);
        Metric(new(859, 480, 238, 60), "SEED", $"{campaign.State.Seed}", Ink.Text);
        if (campaign.EndingIsFinal)
        {
            DrawTrimmed("Ironman: this revocation is final. The save cannot be flown again.", 343, 600, 752, 15, Ink.Amber);
            Control(new(343, 664, 754, 48), "RETURN TO TITLE [ENTER]", ReturnToTitle,
                style: ControlStyle.Primary, glyph: Mark.Menu, primaryFocus: true,
                visible: controllerActive ? "RETURN TO TITLE" : null, shortcut: controllerActive ? PadLabel(Buttons.A) : null);
            return;
        }
        DrawTrimmed("You may fly on without a charter. Ratification is closed to this campaign.", 343, 600, 752, 15, Ink.Dim);
        Control(new(343, 664, 400, 48), "FLY ON [ENTER]", ContinueAfterEnding,
            style: ControlStyle.Primary, glyph: Mark.Pilot, primaryFocus: true,
            visible: controllerActive ? "FLY ON" : null, shortcut: controllerActive ? PadLabel(Buttons.A) : null);
        Control(new(763, 664, 334, 48), "RETURN TO TITLE", ReturnToTitle, glyph: Mark.Menu);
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
        Surface(new(299, 170, 842, 590), Ink.Mint);
        CutFill(new(326, 192, 788, 176), 8, Ink.Mix(Instrument, Ink.Mint, .14f));
        for (var stripe = 0; stripe < 11; stripe++)
        {
            var x = 341 + stripe * 9;
            draw.Line(new(x, 205), new(x + 7, 194), Ink.Alpha(Ink.Mint, 135), 2);
        }
        Section("CHARTER RATIFIED", 343, 211, Ink.Mint, Mark.Charter);
        draw.Head("The Far Claim stands", 342, 246, 52, Ink.Text);
        if (record.Grade is { } grade)
        {
            var tint = grade is "S" or "A" ? Ink.Mint : grade == "B" ? Cyan : Ink.Amber;
            CutOutline(new(906, 207, 190, 144), 6, Ink.Alpha(tint, 170));
            draw.Center("GRADE", new(1001, 217), 17, tint);
            draw.Center(grade, new(1001, 239), 64, tint);
            draw.Center($"{record.Score:N0} / 1,000", new(1001, 309), 23, Ink.Text);
        }
        DrawTrimmed($"Ratified under the {terms.Name}.", 343, 322, 548, 17, Ink.Dim);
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
            style: ControlStyle.Primary, glyph: Mark.Pilot, primaryFocus: true,
            visible: controllerActive ? "CONTINUE PLAYING" : null, shortcut: controllerActive ? PadLabel(Buttons.A) : null);
        Control(new(763, 664, 334, 48), "RETURN TO TITLE", ReturnToTitle, glyph: Mark.Menu);
    }
}

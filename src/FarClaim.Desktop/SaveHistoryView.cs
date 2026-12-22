using FarClaim.Core;
using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

// Research notes 02 and 16: the slot keeps numbered save generations. Settings lists them with their tick
// and lets the player restore an older one. Restoring saves later as a new number, so newer generations stay.
internal sealed partial class FarClaimGame
{
    // Non-null while the Save History panel is open. Read once on opening because listing validates every file.
    private IReadOnlyList<SaveGeneration>? saveHistory;

    private static string CampaignClock(long tick)
    {
        var seconds = tick / Campaign.TicksPerSecond;
        return $"{seconds / 3600}:{seconds / 60 % 60:00}:{seconds % 60:00}";
    }

    private static string RestoredMessage(LoadResult loaded)
    {
        var tick = loaded.Campaign.State.Tick;
        var which = loaded.Generation > 0 ? $"generation {loaded.Generation}" : "the saved campaign";
        return loaded.Recovered
            ? $"Restored {which} at {CampaignClock(tick)}; {loaded.Skipped ?? "the newest save"} was unreadable."
            : $"Restored {which} at {CampaignClock(tick)}.";
    }

    private void OpenSaveHistory()
    {
        if (campaign.IsIronman) return;
        DrainSavePublisher();
        try { saveHistory = Campaign.ListSaveGenerations(saveFile); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            saveHistory = null;
            Toast("Save history unavailable · " + error.Message, false, 8);
        }
    }

    private void RestoreGeneration(long number)
    {
        DrainSavePublisher();
        Restore(number);
    }

    private void DrawSaveHistory()
    {
        if (saveHistory is not { } history) return;
        var rows = Math.Max(1, history.Count);
        var panel = new Rectangle(330, 236, 780, 170 + rows * 66);
        // Modal: the settings underneath are dropped for the frame.
        nextHotspots.Clear();
        draw.Rect(0, 0, Width, canvasHeight, Ink.Alpha(Ink.Background, 196));
        draw.TextLog?.Clear();
        Surface(panel);
        var left = panel.X + 22;
        var width = panel.Width - 44;
        Section("SAVE HISTORY", left, panel.Y + 18);
        DrawTrimmed($"The newest {Campaign.SaveGenerationsKept} saves. A restored one saves on as a new generation.",
            left, panel.Y + 48, width, 14, Ink.Dim);

        var y = panel.Y + 84;
        if (history.Count == 0)
            DrawTrimmed("No numbered generations yet. Save once to start the history.", left, y + 18, width, 15, Ink.Text);
        var newest = history.FirstOrDefault(entry => entry.Readable)?.Number;
        foreach (var entry in history)
        {
            var row = new Rectangle(left, y, width, 56);
            draw.Rect(row.X, row.Bottom + 4, row.Width, 1, Ink.Line);
            var tint = entry.Readable ? Ink.Text : Ink.Red;
            draw.Text($"GENERATION {entry.Number}", row.X, row.Y + 6, 17, tint);
            var detail = entry.Readable
                ? $"Campaign time {CampaignClock(entry.Tick)} · tick {entry.Tick:N0}{(entry.Number == newest ? " · newest" : "")}"
                : "Unreadable · " + (entry.Problem ?? "damaged");
            DrawTrimmed(detail, row.X, row.Y + 32, width - 250, 14, entry.Readable ? Ink.Dim : Ink.Red);
            var number = entry.Number;
            Control(new(row.Right - 230, row.Y + 8, 230, 40), $"RESTORE GENERATION {number}", () => RestoreGeneration(number),
                entry.Readable, visible: "RESTORE",
                disabledReason: entry.Problem ?? "This generation cannot be read.",
                accessibleText: $"Restore generation {number}, tick {entry.Tick:N0}.");
            y += 66;
        }
        Control(new(panel.Right - 252, panel.Bottom - 58, 230, 40), "CLOSE SAVE HISTORY", () => saveHistory = null,
            style: ControlStyle.Primary, visible: "CLOSE",
            shortcut: InputBindings.KeyLabel(bindings.Get(Bind.Back)));
    }
}

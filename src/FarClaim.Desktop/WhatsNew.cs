using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

// Players returning after an update see a short list of changes once. The first line of the
// embedded text is the release key; settings remember the last key shown, and a first-ever
// launch records it silently because a new player has nothing to compare against.
internal sealed partial class FarClaimGame
{
    private static readonly string[] WhatsNewText = LoadWhatsNew();
    private static string WhatsNewRelease => WhatsNewText[0];
    private bool whatsNewOpen;

    private static string[] LoadWhatsNew()
    {
        using var stream = typeof(FarClaimGame).Assembly.GetManifestResourceStream("FarClaim.Desktop.Assets.WhatsNew.txt");
        if (stream is null) return ["FAR CLAIM"];
        using var reader = new StreamReader(stream);
        var lines = reader.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return lines.Length == 0 ? ["FAR CLAIM"] : lines;
    }

    // Returns true when settings changed and should be saved.
    private bool ReviewWhatsNew(bool firstLaunch)
    {
        if (settings.LastSeenRelease == WhatsNewRelease) return false;
        whatsNewOpen = !firstLaunch;
        if (firstLaunch) settings.LastSeenRelease = WhatsNewRelease;
        return firstLaunch;
    }

    private void CloseWhatsNew(bool openHandbook)
    {
        whatsNewOpen = false;
        settings.LastSeenRelease = WhatsNewRelease;
        if (probeDirectory is null) settings.Save(GameSettings.SettingsPath);
        if (!openHandbook) return;
        handbookPage = HandbookPage.WhatsNew;
        Navigate(Deck.Help);
    }

    // Modal: controls underneath are dropped for the frame so only the panel can be activated.
    private void DrawWhatsNew()
    {
        nextHotspots.Clear();
        draw.Rect(0, 0, Width, canvasHeight, Ink.Alpha(Ink.Background, 196));
        // Text under the scrim is covered, so the contrast gate judges only the panel.
        draw.TextLog?.Clear();
        var panel = new Rectangle(300, 170, 840, 92 + (WhatsNewText.Length - 1) * 44 + 70);
        Surface(panel, Cyan);
        Section("WHAT'S NEW", panel.X + 26, panel.Y + 22, Ink.Amber, Mark.Charter);
        DrawTrimmed(WhatsNewRelease, panel.X + 26, panel.Y + 50, panel.Width - 52, 15, Ink.Dim);
        DrawWhatsNewLines(panel.X + 26, panel.Y + 84, panel.Width - 52);
        var buttons = panel.Bottom - 60;
        Control(new(panel.X + 26, buttons, 380, 40), "CLOSE WHAT'S NEW", () => CloseWhatsNew(false),
            style: ControlStyle.Primary, glyph: Mark.Check, primaryFocus: true, visible: "CONTINUE");
        Control(new(panel.Right - 406, buttons, 380, 40), "OPEN WHAT'S NEW IN HANDBOOK", () => CloseWhatsNew(true),
            glyph: Mark.Menu, visible: "KEEP IN HANDBOOK");
    }

    private void DrawWhatsNewLines(int x, int y, int width)
    {
        for (var i = 1; i < WhatsNewText.Length; i++)
        {
            DrawMark(Mark.Check, new(x + 7, y + 9), 6, Ink.Mint);
            var line = WhatsNewText[i];
            var fit = draw.Mono.Fit(line, 15, width - 24);
            if (fit < line.Length && line.AsSpan(0, fit).LastIndexOf(' ') is var space and > 0) fit = space;
            draw.Text(line.AsSpan(0, fit), x + 24, y, 15, Ink.Text);
            if (fit < line.Length) DrawTrimmed(line.AsSpan(fit).TrimStart(), x + 24, y + 19, width - 24, 15, Ink.Text);
            y += 44;
        }
    }

    private void DrawWhatsNewPage()
    {
        var area = new Rectangle(38, 260, 1364, 92 + (WhatsNewText.Length - 1) * 44);
        Surface(area, Cyan);
        Section("WHAT'S NEW", area.X + 22, area.Y + 20, Ink.Amber, Mark.Charter);
        DrawTrimmed(WhatsNewRelease, area.X + 22, area.Y + 48, area.Width - 44, 15, Ink.Dim);
        DrawWhatsNewLines(area.X + 22, area.Y + 80, area.Width - 44);
    }
}

using FarClaim.Core;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private OverviewTab overview;
    private int overviewPage;
    private int fixIndex;
    private bool pinSort;
    private IReadOnlyList<OverviewRow>? heldOverview;
    private TacticalBookmark? chartFix;
    private RelicKind selectedRelic;

    private string LensName => atlasLens switch
    {
        AtlasLens.OreRichness => "ORE RICHNESS",
        AtlasLens.FluxNetwork => "FLUX NETWORK",
        AtlasLens.CommercialInfluence => "COMMERCIAL INFLUENCE",
        AtlasLens.RaiderThreat => "RAIDER THREAT",
        _ => "STANDARD"
    };

    private static string Words(string name) =>
        System.Text.RegularExpressions.Regex.Replace(name, "(?<=[a-z])(?=[A-Z])", " ");

    private void DrawTelemetry()
    {
        var pilot = campaign.Flagship;
        var sector = pilot.Sector;
        var holding = pinSort || lastKeyboard.IsKeyDown(Keys.LeftShift) || lastKeyboard.IsKeyDown(Keys.RightShift);
        if (!holding) heldOverview = null;
        var rows = holding ? heldOverview ??= campaign.GetSectorOverview(overview) : campaign.GetSectorOverview(overview);
        Surface(new(41, 254, 780, 580), Cyan);
        Section(Catalog.Sector(sector).Name.ToUpperInvariant(), 66, 280, Cyan, Mark.Scanner);
        draw.Right($"{Words(campaign.GetSecurityTier(sector).ToString())}    /    {rows.Count} CONTACTS", 795, 280, 15, Ink.Dim);
        foreach (var page in Enum.GetValues<OverviewTab>())
            TabButton(new(66 + (int)page * 184, 318, 177, 36), page.ToString().ToUpperInvariant(), () =>
            {
                overview = page;
                overviewPage = 0;
                heldOverview = null;
            }, true, overview == page);
        const int perPage = 9;
        var pages = Math.Max(1, (rows.Count + perPage - 1) / perPage);
        overviewPage = Math.Clamp(overviewPage, 0, pages - 1);
        for (var i = 0; i < perPage && overviewPage * perPage + i < rows.Count; i++)
        {
            var row = rows[overviewPage * perPage + i];
            var y = 379 + 41 * i;
            draw.Rect(66, y - 8, 728, 1, Ink.Line);
            DrawTrimmed(row.Label, 66, y, 206, 16, Ink.Text);
            DrawTrimmed(row.Category, 286, y, 153, 15, Cyan);
            DrawTrimmed(row.Detail, 450, y, 204, 15, Ink.Dim);
            draw.Right($"{row.Distance:0} U", 795, y, 16, Ink.Text);
        }
        if (rows.Count == 0) Label("No matching contacts in this sector.", 66, 390);
        TabButton(new(66, 766, 306, 40), holding ? "FROZEN SNAPSHOT" : "FREEZE LIST   /   HOLD SHIFT",
            () => pinSort = !pinSort, true, holding);
        Button(new(521, 766, 75, 40), "PREV", () => overviewPage--, overviewPage > 0);
        draw.Center($"{overviewPage + 1} / {pages}", new(657, 775), 15, Ink.Text);
        Button(new(720, 766, 75, 40), "NEXT", () => overviewPage++, overviewPage < pages - 1);

        Surface(new(841, 254, 560, 580), Ink.Amber);
        Section("FLIGHT TOOLS", 867, 280, Ink.Amber, Mark.Drive);
        var tow = campaign.TowedCargo;
        Button(new(867, 315, 246, 38), tow == null ? "TOW NEAREST CARGO" : $"RELEASE TOW · {tow.Units} T",
            () => Apply(new ToggleTowAnchor()), !pilot.Docked && !pilot.ToolsStowed);
        Button(new(1126, 315, 249, 38), pilot.ToolsStowed ? "DEPLOY TOOLS" : "STOW TOOLS",
            () => Apply(new ToggleStowedTools()), !pilot.Docked && tow == null);
        DrawTrimmed(pilot.ToolsStowed ? "Agile flight. Tractor and cutters offline." :
            "Tow one visible load within 150 u. Stow to turn faster.", 867, 367, 503, 14, Ink.Dim);
        Section("NAVIGATION FIXES", 867, 418, Cyan, Mark.Transit);
        var marks = campaign.State.Bookmarks?.Where(item => item.Sector == sector).ToArray() ?? [];
        fixIndex = Math.Clamp(fixIndex, 0, Math.Max(0, marks.Length - 1));
        var fix = marks.ElementAtOrDefault(fixIndex);
        Control(new(867, 454, 508, 35), fix is null ? "NO LOCAL FIXES" :
            $"{fix.Label}   /   {fix.Position.X:0}, {fix.Position.Y:0}   ·   NEXT",
            () => fixIndex = (fixIndex + 1) % marks.Length, marks.Length > 1);
        Button(new(867, 499, 164, 36), "SAVE POSITION", () =>
        {
            if (Apply(new DropBookmark(sector, $"Fix {campaign.State.Tick}", pilot.Position)).Ok)
            {
                fixIndex = marks.Length;
                heldOverview = null;
            }
        });
        Button(new(1041, 499, 161, 36), "APPROACH", () =>
        {
            Navigate(Deck.Cockpit);
            chartFix = fix;
            reference = Reference.Bookmark;
            showHelm = true;
            maneuver = Maneuver.Approach;
        }, fix != null && !pilot.Docked);
        Button(new(1212, 499, 163, 36), "REMOVE", () =>
        {
            Apply(new RemoveBookmark(fix!.Id));
            heldOverview = null;
        }, fix != null);

        Section("RELIC ARCHIVE", 867, 569, Ink.Mint, Mark.Relics);
        var available = campaign.HasRelic(selectedRelic);
        var cooldown = Math.Max(0, (campaign.State.Exploration?.RelicTriumphCooldownUntil ?? 0) - campaign.State.Tick);
        Button(new(867, 605, 269, 36), $"{Words(selectedRelic.ToString())}  >", () => selectedRelic = NextEnum(selectedRelic));
        Button(new(1149, 605, 226, 36), !available ? "NOT RECOVERED" : cooldown > 0 ?
            $"RECHARGING · {(cooldown + 59) / 60} S" : "ACTIVATE TRIUMPH", () =>
            Apply(new ActivateRelicTriumph(selectedRelic)), available && cooldown == 0);
        var description = selectedRelic switch
        {
            RelicKind.FluxCondenser => "Cooler drives  /  Recharge relays by up to 15 s",
            RelicKind.PreCollapseBeacon => "Better probe intel  /  +25 authority and +100 data",
            RelicKind.AegisMatrix => "Shield trickle  /  Refill all fleet shields",
            _ => "Cheaper probes  /  Survey all charted belts"
        };
        DrawTrimmed(description, 867, 653, 506, 14, Ink.Dim);
        Section("ATLAS LENS", 867, 711, Cyan, Mark.Atlas);
        Button(new(867, 756, 270, 40), $"{LensName}  >", () => atlasLens = NextEnum(atlasLens));
        Button(new(1150, 756, 225, 40), "SHOW IN ATLAS", () => { selectedSector = sector; Navigate(Deck.Atlas); });
    }
}

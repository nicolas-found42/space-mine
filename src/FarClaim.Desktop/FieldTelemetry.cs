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
    private readonly OverviewOrdering overviewOrdering = new();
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
        SynchronizeOverviewScope();
        var holding = pinSort || lastKeyboard.IsKeyDown(Keys.LeftShift) || lastKeyboard.IsKeyDown(Keys.RightShift);
        var live = campaign.GetSectorOverview(overview);
        var rows = overviewOrdering.Arrange(live, holding);
        if (revealOverviewSelection && selectedOverviewContact is { } selected)
        {
            for (var index = 0; index < rows.Count; index++)
                if (rows[index]?.Contact == selected) { overviewPage = index / OverviewPageSize; break; }
            revealOverviewSelection = false;
        }
        Surface(new(41, 254, 780, 580));
        Section(campaign.Spec(sector).Name.ToUpperInvariant(), 66, 280);
        draw.Right($"{Words(campaign.GetSecurityTier(sector).ToString())} · {Counted(live.Count, "contact")}", 795, 280, 15, Ink.Dim);
        foreach (var page in Enum.GetValues<OverviewTab>())
            TabButton(new(66 + (int)page * 184, 318, 177, 36), page.ToString().ToUpperInvariant(), () =>
            {
                overview = page;
                overviewPage = 0;
                overviewOrdering.Clear();
            }, true, overview == page);
        var pages = Math.Max(1, (rows.Count + OverviewPageSize - 1) / OverviewPageSize);
        overviewPage = Math.Clamp(overviewPage, 0, pages - 1);
        for (var i = 0; i < OverviewPageSize && overviewPage * OverviewPageSize + i < rows.Count; i++)
        {
            var y = 379 + 41 * i;
            var position = overviewPage * OverviewPageSize + i;
            if (rows[position] is not { } row)
            {
                DrawTrimmed("CONTACT LEFT VIEW", 77, y, 310, 13, Ink.Dim);
                continue;
            }
            var selectedRow = row.Contact == selectedOverviewContact;
            var box = new Rectangle(66, y - 7, 728, 36);
            Control(box, $"OVERVIEW CONTACT {row.Contact.Kind} {row.Contact.Id}",
                () => SelectOverviewContact(row.Contact, revealRow: false), selected: selectedRow, style: ControlStyle.Item, visible: "",
                accessibleText: $"{row.Label}, {row.Category}");
            if (selectedRow)
            {
                Fill(box, Ink.Select);
                Frame(box, Ink.Amber);
            }
            else draw.Rect(box.X, box.Bottom + 2, box.Width, 1, Ink.Line);
            DrawTrimmed(row.Label, 77, y, 194, 16, Ink.Text);
            DrawTrimmed(row.Category, 286, y, 153, 15, Ink.Dim);
            DrawTrimmed(row.Detail, 450, y, 204, 15, Ink.Dim);
            draw.Right($"{row.Distance:0} U", 780, y, 16, Ink.Text);
        }
        if (live.Count == 0 && rows.Count == 0) Label("No matching contacts in this sector.", 66, 390);
        Control(new(66, 766, 306, 40), "LOCK ROW ORDER", () => pinSort = !pinSort, selected: holding,
            style: ControlStyle.Toggle, visible: "Lock row order (hold Shift)");
        Button(new(521, 766, 75, 40), "PREV", () => overviewPage--, overviewPage > 0, disabledReason: "ALREADY AT THE FIRST PAGE");
        draw.Center($"{overviewPage + 1} / {pages}", new(657, 775), 15, Ink.Text);
        Button(new(720, 766, 75, 40), "NEXT", () => overviewPage++, overviewPage < pages - 1, disabledReason: "NO MORE CONTACTS");

        Surface(new(841, 254, 560, 580));
        Control(new(1125, 264, 250, 37), "TOGGLE OVERVIEW TOOLS", () => overviewTools = !overviewTools,
            visible: overviewTools ? "CONTACT MAP" : "FLIGHT TOOLS");
        if (!overviewTools)
        {
            DrawOverviewMap(live);
            return;
        }
        Section("FLIGHT TOOLS", 867, 280);
        var tow = campaign.TowedCargo;
        Button(new(867, 315, 246, 38), tow == null ? "TOW NEAREST CARGO" : $"RELEASE TOW · {tow.Units} T",
            () => Apply(new ToggleTowAnchor()), !pilot.Docked && !pilot.ToolsStowed,
            disabledReason: pilot.Docked ? "UNDOCK TO TOW CARGO" : "DEPLOY TOOLS TO TOW CARGO");
        Button(new(1126, 315, 249, 38), pilot.ToolsStowed ? "DEPLOY TOOLS" : "STOW TOOLS",
            () => Apply(new ToggleStowedTools()), !pilot.Docked && tow == null,
            disabledReason: pilot.Docked ? "UNDOCK TO CHANGE TOOLS" : "RELEASE THE TOW FIRST");
        DrawTrimmed(pilot.ToolsStowed ? "Agile flight. Tractor and cutters offline." :
            "Tow one visible load within 150 u. Stow to turn faster.", 867, 367, 503, 14, Ink.Dim);
        Section("NAVIGATION FIXES", 867, 418);
        var marks = campaign.State.Bookmarks?.Where(item => item.Sector == sector).ToArray() ?? [];
        fixIndex = Math.Clamp(fixIndex, 0, Math.Max(0, marks.Length - 1));
        var fix = marks.ElementAtOrDefault(fixIndex);
        Cycler(new(867, 454, 508, 35), fix is null ? "NO LOCAL FIXES" : $"{fix.Label} · {fix.Position.X:0}, {fix.Position.Y:0}",
            () => fixIndex = (fixIndex + 1) % marks.Length, marks.Length > 1,
            disabledReason: marks.Length == 0 ? "SAVE A POSITION TO MAKE A FIX" : "ONLY ONE FIX IN THIS SECTOR");
        Button(new(867, 499, 164, 36), "SAVE POSITION", () =>
        {
            if (Apply(new DropBookmark(sector, $"Fix {campaign.State.Tick}", pilot.Position)).Ok)
                fixIndex = marks.Length;
        });
        Button(new(1041, 499, 161, 36), "APPROACH", () =>
        {
            Navigate(Deck.Cockpit);
            chartFix = fix;
            reference = Reference.Bookmark;
            showHelm = true;
            maneuver = Maneuver.Approach;
        }, fix != null && !pilot.Docked, disabledReason: fix == null ? "NO FIX SELECTED" : "UNDOCK TO APPROACH A FIX");
        Control(new(1212, 499, 163, 36), "REMOVE", () =>
        {
            Apply(new RemoveBookmark(fix!.Id));
        }, fix != null, style: ControlStyle.Hazard, disabledReason: "NO FIX SELECTED");

        Section("RELIC ARCHIVE", 867, 569);
        var available = campaign.HasRelic(selectedRelic);
        var cooldown = Math.Max(0, (campaign.State.Exploration?.RelicTriumphCooldownUntil ?? 0) - campaign.State.Tick);
        Button(new(867, 605, 269, 36), $"{Words(selectedRelic.ToString())}  >", () => selectedRelic = NextEnum(selectedRelic));
        Button(new(1149, 605, 226, 36), !available ? "NOT RECOVERED" : cooldown > 0 ?
            $"RECHARGING · {(cooldown + 59) / 60} S" : "ACTIVATE TRIUMPH", () =>
            Apply(new ActivateRelicTriumph(selectedRelic)), available && cooldown == 0,
            disabledReason: !available ? "RECOVER THIS RELIC FIRST" : "TRIUMPH IS RECHARGING");
        var description = selectedRelic switch
        {
            RelicKind.FluxCondenser => "Cooler drives. Triumph recharges relays by up to 15 s.",
            RelicKind.PreCollapseBeacon => "Better probe intel. Triumph gives 25 authority and 100 data.",
            RelicKind.AegisMatrix => "Slow shield repair. Triumph refills all fleet shields.",
            _ => "Cheaper probes. Triumph surveys all charted belts."
        };
        DrawTrimmed(description, 867, 653, 506, 14, Ink.Dim);
        Section("ATLAS LENS", 867, 711);
        Button(new(867, 756, 270, 40), $"{LensName}  >", () => atlasLens = NextEnum(atlasLens));
        Button(new(1150, 756, 225, 40), "SHOW IN ATLAS", () => { selectedSector = sector; Navigate(Deck.Atlas); });
    }
}

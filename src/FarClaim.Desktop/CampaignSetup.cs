using FarClaim.Core;
using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private readonly CampaignConfig setup = new() { Seed = Random.Shared.Next() };
    private int systemCount = Catalog.SectorCount;
    private int driftCount;
    private bool denseLanes;
    private (int Seed, int Systems, int Drift, bool Dense) previewKey;
    private CampaignConfig? previewChart;

    private CampaignConfig PreviewConfig()
    {
        var key = (setup.Seed, systemCount, driftCount, denseLanes);
        if (previewChart is null || key != previewKey)
        {
            previewChart = Campaign.GenerateChart(setup.Seed, systemCount, driftCount, denseLanes);
            previewKey = key;
        }
        var chart = previewChart;
        chart.AsteroidRichness = setup.AsteroidRichness;
        chart.RivalAggression = setup.RivalAggression;
        chart.SecurityRadius = setup.SecurityRadius;
        chart.RivalCount = setup.RivalCount;
        chart.CrisisStrength = setup.CrisisStrength;
        chart.CrisisEnabled = setup.CrisisEnabled && !setup.PeacefulSandbox;
        chart.PeacefulSandbox = setup.PeacefulSandbox;
        chart.Ironman = setup.Ironman;
        chart.RelaxedDeadlines = setup.RelaxedDeadlines;
        return chart;
    }

    private void BeginExpedition()
    {
        campaign = Campaign.NewConfigured(PreviewConfig());
        operationsOpen = charterCouncilOpen = focusWakeChoices = false;
        charterRewardAward = -1;
        branch = Branch.Passage;
        toastSeconds = 0;
        camera = X(campaign.Flagship.Position);
        selectedShip = campaign.Flagship.Id;
        selectedSector = campaign.Flagship.Sector;
        selectedJump = FirstLane(selectedSector);
        campaignDirty = true;
        saveRevision++;
        Navigate(Deck.Cockpit);
        flightClock.Reset();
        if (probeDirectory is null) Save(announce: false);
    }

    private void DrawSetup()
    {
        if (trainingOpen) { DrawTraining(); return; }
        if (demoEnded)
        {
            DrawDemoEnd();
            return;
        }
        if (modMenu) { DrawMods(); return; }
        if (drillMenu)
        {
            DrawDrillMenu();
            return;
        }
        var chart = PreviewConfig();
        draw.Head(demoMode ? "Far Claim demo" : "Chart a new campaign", 76, 53, 59, Ink.Text);
        draw.Text("FREEHOLD SURVEY OFFICE", 80, 126, 17, Cyan);
        Surface(new(76, 186, 612, 550), Cyan);
        Surface(new(714, 186, 650, 550), Ink.Amber);
        Section("EXPEDITION SETTINGS", 106, 213, Cyan, Mark.Menu);
        void Range(int row, string label, string value, Action<int> change)
        {
            int y = 255 + row * 52;
            Label(label, 106, y + 10, Ink.Text);
            Button(new(378, y, 42, 38), "-", () => change(-1));
            draw.Center(value, new(516, y + 9), 17, Ink.Text);
            Button(new(614, y, 42, 38), "+", () => change(1));
        }
        void Toggle(int row, string label, bool value, Action action)
        {
            int y = 255 + row * 52;
            Label(label, 106, y + 10, Ink.Text);
            TabButton(new(378, y, 278, 38), value ? "ON" : "OFF", action, true, value);
        }
        Range(0, "Campaign seed", setup.Seed.ToString(), i => setup.Seed = unchecked(setup.Seed + i));
        Range(1, "Charted systems", systemCount.ToString(), i => systemCount = Math.Clamp(systemCount + i, 9, Catalog.SectorCount));
        Range(2, "Deadspace passages", driftCount.ToString(), i => driftCount = Math.Clamp(driftCount + i, 0, 2));
        Range(3, "Belt richness", $"{setup.AsteroidRichness:0.00}×", i =>
            setup.AsteroidRichness = Math.Clamp(setup.AsteroidRichness + i * .25f, .5f, 2f));
        Range(4, "Rival aggression", setup.PeacefulSandbox ? "PEACEFUL" : $"{setup.RivalAggression:0.00}×",
            i => setup.RivalAggression = Math.Clamp(setup.RivalAggression + i * .25f, .5f, 2f));
        Range(5, "Crisis strength", setup.PeacefulSandbox || !setup.CrisisEnabled ? "OFF" : $"{setup.CrisisStrength:0.00}×", i =>
        {
            var level = (setup.CrisisEnabled ? setup.CrisisStrength : 0f) + .5f * i;
            setup.CrisisEnabled = level > 0;
            setup.CrisisStrength = Math.Clamp(level, .5f, 2);
        });
        Toggle(6, "Peaceful sandbox", setup.PeacefulSandbox, () => setup.PeacefulSandbox = !setup.PeacefulSandbox);
        Toggle(7, "Ironman", setup.Ironman, () => setup.Ironman = !setup.Ironman);
        Toggle(8, "Relaxed deadlines", setup.RelaxedDeadlines, () => setup.RelaxedDeadlines = !setup.RelaxedDeadlines);

        Button(new(1041, 207, 37, 36), "-", () => setup.RivalCount = Math.Max(0, setup.RivalCount - 1));
        draw.Center($"{setup.RivalCount} RIVAL FLEETS", new(1192, 215), 15, Ink.Text);
        Button(new(1298, 207, 37, 36), "+", () => setup.RivalCount = Math.Min(3, setup.RivalCount + 1));
        Section("LANE PREVIEW", 746, 213, Ink.Amber, Mark.Atlas);
        Vector2 PointAt(SectorId id) => new Vector2(728, 230) + chart.Geography![id.Value].Map * new Vector2(610, 342);
        foreach (var (a,b) in chart.Lanes!)
            if (!chart.Uncharted.Contains(a) && !chart.Uncharted.Contains(b))
                draw.Line(PointAt(new(a)), PointAt(new(b)), Ink.Alpha(Cyan, 128), 2);
        foreach (var sector in campaign.State.Sectors)
        {
            if (chart.Uncharted.Contains(sector.Id.Value)) continue;
            var point = PointAt(sector.Id);
            var drift = chart.DeadspaceSectors.Contains(sector.Id.Value);
            var color = drift ? Ink.Amber : sector.Id == Catalog.Home ? Ink.Mint :
                sector.Id.Value is 5 or 8 or 9 ? Ink.Red : Cyan;
            if (sector.Id == Catalog.Home) draw.Circle(point, 10, Ink.Mint, 2, 16);
            draw.Circle(point, 7, color, 2, 16);
            if (drift) draw.Line(point - new Vector2(7), point + new Vector2(7), color, 2);
            draw.Rect(point.X - 10, point.Y + 8, 20, 15, Ink.Background);
            draw.Center(chart.Geography![sector.Id.Value].Mark, point + new Vector2(0, 9), 12, Ink.Text);
        }
        DrawTrimmed("Mint is home. Red marks rivals. Slashes mark transit only.", 746, 593, 584, 15, Ink.Dim);
        Label(setup.Ironman ? "Ironman autosaves. In-flight restore is disabled." :
            "Standard saves allow in-flight restore.", 746, 636, Ink.Text);
        DrawTrimmed(setup.PeacefulSandbox ? "Peaceful flight disables war and frontier crises." :
            "Inactive fleets keep their ports open for trade.", 746, 675, 584, 15, Ink.Text);
        DrawTrimmed(setup.RelaxedDeadlines ? "Freight contracts allow half again as long to deliver." :
            "Freight contracts run on standard delivery windows.", 746, 712, 584, 15, Ink.Text);
        Control(new(730, 68, 150, 46), "DATA MODS", () => modMenu = true);
        Control(new(892, 68, 164, 46), "PRACTICE", OpenDrills, glyph: Mark.Pilot);
        Control(new(1068, 68, 296, 46), denseLanes ? "LANES   /   DENSE" : "LANES   /   STANDARD",
            () => denseLanes = !denseLanes, glyph: Mark.Atlas);
        Button(new(76, 770, 282, 54), "RANDOM SEED", () => setup.Seed = Random.Shared.Next());
        Control(new(380, 770, 492, 54),
            $"CORE SECURITY   /   {setup.SecurityRadius} HOP{(setup.SecurityRadius == 1 ? "" : "S")} FROM HOME",
            () => setup.SecurityRadius = (setup.SecurityRadius + 1) % 3, glyph: Mark.Station);
        Control(new(914, 770, 450, 54), "LAUNCH EXPEDITION", BeginExpedition,
            style: ControlStyle.Primary, glyph: Mark.Pilot, primaryFocus: true);
    }
}
